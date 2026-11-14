using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HybridCPU.Compiler.HardwareBridge.Hwir;
using System.Text.Json.Serialization;
using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

static void Require(bool condition, string detail)
{
    if (!condition) throw new InvalidOperationException(detail);
}

static async Task<(int Exit, JsonDocument Report, string Text)> Run(params string[] command)
{
    var previous = Console.Out;
    using var writer = new StringWriter();
    try
    {
        Console.SetOut(writer);
        var exit = await CircuitWeave.Cli.Program.Main(command);
        var text = writer.ToString();
        return (exit, JsonDocument.Parse(text), text);
    }
    finally
    {
        Console.SetOut(previous);
    }
}

static string Code(JsonDocument report) =>
    report.RootElement.GetProperty("diagnostic").GetProperty("code").GetString()!;
static string Status(JsonDocument report) =>
    report.RootElement.GetProperty("status").GetString()!;
static void NotRun(JsonDocument report, string name)
{
    var stages = report.RootElement.GetProperty("stages").EnumerateArray();
    Require(stages.Any(s => s.GetProperty("stage").GetString() == name &&
        s.GetProperty("status").GetString() == "NotRun"), name + " falsely promoted");
}

var fixture = Path.Combine(AppContext.BaseDirectory, "fixtures");
var golden = Path.Combine(fixture, "ScalarAluOps.golden.txt");
var manifest = Path.Combine(fixture, "bindings.v0.2.json");
Require(File.Exists(golden) && File.Exists(manifest), "Exact pinned fixtures must be copied");
var bytes = File.ReadAllBytes(golden);
var prefix = Encoding.ASCII.GetBytes($"blob {bytes.Length}\0");
var gitObject = prefix.Concat(bytes).ToArray();
var gitSha = Convert.ToHexString(SHA1.HashData(gitObject)).ToLowerInvariant();
Require(gitSha == "c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc",
    "Fixture must have the exact original Git blob SHA-1");
Require(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() ==
    "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe",
    "Fixture SHA-256 must be pinned independently of the older Git blob SHA-1");


// Recreate an independently mutated in-memory scalar design to compute its
// *valid* scalar canonical digest. A stale digest alone is not an adequate
// mutation test for an alternate (but semantically well-typed) instruction.
static string ScalarDigestFromArtifact(JsonNode artifact)
{
    var h = artifact["hwir"]!;
    var options = new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
    T Decode<T>(JsonNode? value) => JsonSerializer.Deserialize<T>(value!.ToJsonString(), options)!;
    var ports = Decode<HwPortContract[]>(h["ports"]);
    var origin = Decode<HwSourceOrigin>(h["origin"]);
    var toolchain = Decode<HwToolchainIdentity>(h["toolchain"]);
    var contract = Decode<HwHardwareContract>(h["contract"]);
    var nodes = new List<HwNode>();
    foreach (var raw in h["nodes"]!.AsArray())
    {
        var n = raw!;
        var nodeOrigin = Decode<HwSourceOrigin>(n["origin"]);
        switch (n["kind"]!.GetValue<string>())
        {
            case "op":
                nodes.Add(new HwOperationNode(
                    n["id"]!.GetValue<string>(),
                    n["opcode"]!.GetValue<string>(),
                    Decode<string[]>(n["operands"]),
                    Decode<HwBitVectorType>(n["resultType"]),
                    Decode<HwOverflowMode>(n["overflow"]),
                    Decode<HwFaultSemantics>(n["faults"]), nodeOrigin));
                break;
            case "drive":
                nodes.Add(new HwOutputDriveNode(n["id"]!.GetValue<string>(),
                    n["outputPort"]!.GetValue<string>(),
                    n["value"]!.GetValue<string>(), nodeOrigin));
                break;
            default:
                throw new Exception("Unexpected original fixture node kind.");
        }
    }
    var module = new HwModule(h["moduleId"]!.GetValue<string>(),
        h["moduleName"]!.GetValue<string>(), ports, nodes, [], contract, origin);
    var design = new HwDesign(h["schemaVersion"]!.GetValue<string>(),
        h["topModule"]!.GetValue<string>(), [module], toolchain, []);
    var validation = new ScalarCombinationalHardwareIrValidator().Validate(design);
    Require(validation.Accepted && validation.Validated is not null,
        "Mutated graph must still pass the real general scalar validator");
    return validation.Validated!.CanonicalDigest;
}

var root = Path.Combine(Path.GetTempPath(), "cw-p14-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    // Help is intentionally human-readable; command results are JSON.
    var previousHelpOutput = Console.Out;
    using var helpWriter = new StringWriter();
    int helpExit;
    try
    {
        Console.SetOut(helpWriter);
        helpExit = await CircuitWeave.Cli.Program.Main(["--help"]);
    }
    finally
    {
        Console.SetOut(previousHelpOutput);
    }
    Require(helpExit == 0 && helpWriter.ToString().Contains("candidate addword") &&
        helpWriter.ToString().Contains("NotRun") &&
        helpWriter.ToString().Contains("hwir validate"),
        "Help must advertise actual bounded candidate scope");

    var cmd = new[] { "candidate", "addword", "--golden-source", golden,
        "--manifest", manifest, "--output", root };
    var a = await Run(cmd);
    Require(a.Exit == 0 && Status(a.Report) == "candidateOnly" &&
        Code(a.Report) == "HWC1401", "Pinned Golden candidate CLI must succeed");
    var report = a.Report.RootElement;
    var digests = report.GetProperty("digests");
    Require(digests.GetProperty("sourceGitBlobSha1").GetString() == gitSha &&
        digests.GetProperty("sourceSha256").GetString() ==
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() &&
        digests.GetProperty("ownedClosureSha256").GetString()!.Length == 64 &&
        digests.GetProperty("hwirSha256").GetString()!.Length == 64,
        "Actual input/source/closure/HWIR digests required");
    Require(digests.GetProperty("bridgeSnapshotSha256").GetString()?.Length == 64 &&
        digests.GetProperty("bridgeMetadataSha256").GetString() ==
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(object).Assembly.Location))).ToLowerInvariant(),
        "HardwareBridge capture and actual CoreLib identity included");
    NotRun(a.Report, "rtlEmission");
    NotRun(a.Report, "formalVerification");
    NotRun(a.Report, "independentVerification");
    NotRun(a.Report, "acceptedBinding");

    var names = report.GetProperty("artifacts").EnumerateArray()
        .Select(x => x.GetString()!).ToArray();
    Require(names.Length == 2 && names.All(x => File.Exists(Path.Combine(root, x))),
        "Both immutable artifacts must exist");
    var artifact = Path.Combine(root, names[0]);
    var save = await Run("hwir", "validate", artifact);
    Require(save.Exit == 0 && Code(save.Report) == "HWC1410" &&
        save.Report.RootElement.GetProperty("hwirSha256").GetString() ==
            digests.GetProperty("hwirSha256").GetString(),
        "HWIR scalar semantics replay must preserve digest");
    NotRun(save.Report, "sourceRecompilation");
    NotRun(save.Report, "formalVerification");
    var inspect = await Run("hwir", "inspect", artifact);
    Require(inspect.Exit == 0 &&
        inspect.Report.RootElement.GetProperty("nodes").GetInt32() >= 6,
        "Real typed nodes must be inspectable");

    var b = await Run(cmd);
    Require(b.Exit == 0 && b.Text == a.Text &&
        Directory.EnumerateFiles(root).Count() == 2,
        "Deterministic replay must reuse byte-identical content-addressed output");
    Require(File.ReadAllBytes(Path.Combine(root, names[1]))
        .SequenceEqual(Encoding.UTF8.GetBytes(a.Text[..^Environment.NewLine.Length] + "\n")),
        "Saved report must be identical to machine-readable stdout");

    var changed = Path.Combine(root, "altered-source.txt");
    var mutation = (byte[])bytes.Clone();
    mutation[mutation.Length / 2] ^= 1;
    File.WriteAllBytes(changed, mutation);
    var wrongSource = await Run("candidate", "addword", "--golden-source", changed,
        "--manifest", manifest, "--output", root);
    Require(wrongSource.Exit == 2 && Code(wrongSource.Report) == "HWG0601",
        "Wrong Golden source blob must be refused");

    // Real Studio publication uses the same pinned compiler and HWIR admission.
    var studioRoot = Path.Combine(root, "studio");
    Directory.CreateDirectory(studioRoot);
    var publishArgs = new[] { "studio", "publish-addword", "--golden-source", golden,
        "--manifest", manifest, "--output", studioRoot };
    var published = await Run(publishArgs);
    Require(published.Exit == 0 && Code(published.Report) == "HWC1413", "Studio publication succeeds");
    var studioManifest = Path.Combine(studioRoot, "studio.project.json");
    var initialManifest = File.ReadAllBytes(studioManifest);
    using (var project = JsonDocument.Parse(initialManifest))
    {
        Require(project.RootElement.GetProperty("projectId").GetString() == "hybridcpu-addword",
            "Studio project identity");
        var entries = project.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        Require(entries.Any(e => e.GetProperty("kind").GetString() == "bridgeProvenance"),
            "HardwareBridge provenance is included in the immutable manifest");
        Require(entries.Any(e => e.GetProperty("kind").GetString() == "hardwareIr") &&
            !entries.Any(e => e.GetProperty("kind").GetString() == "systemVerilog"),
            "HWIR published without fabricated RTL");
        foreach (var entry in entries)
        {
            var relative = entry.GetProperty("relativePath").GetString()!;
            Require(relative.StartsWith("snapshots/", StringComparison.Ordinal), "immutable path");
            var contents = File.ReadAllBytes(Path.Combine(studioRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            Require(Convert.ToHexString(SHA256.HashData(contents)).ToLowerInvariant() ==
                entry.GetProperty("sha256").GetString(), "published artifact hash");
        }
    }
    var replay = await Run(publishArgs);
    Require(replay.Exit == 0 && File.ReadAllBytes(studioManifest).SequenceEqual(initialManifest) &&
        replay.Report.RootElement.GetProperty("snapshotDigest").GetString() ==
        published.Report.RootElement.GetProperty("snapshotDigest").GetString(), "deterministic snapshot reuse");
    var rejectedPublish = await Run("studio", "publish-addword", "--golden-source", changed,
        "--manifest", manifest, "--output", studioRoot);
    Require(rejectedPublish.Exit == 2 && Code(rejectedPublish.Report) == "HWG0601" &&
        File.ReadAllBytes(studioManifest).SequenceEqual(initialManifest),
        "changed source cannot replace last good Studio manifest");

    var inventoryRoot = Path.Combine(root, "studio-inventory");
    Directory.CreateDirectory(inventoryRoot);
    var inventoryPath = Path.Combine(root, "source-inventory.json");
    File.WriteAllText(inventoryPath, "{\"schema\":\"circuitweave.source-coverage-index/v1\",\"disposition\":\"incomplete-unqualified\",\"semanticReportSha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"project\":\"model.csproj\",\"configuration\":\"Debug\",\"symbols\":[]}");
    var withoutEvidence = await Run("studio", "publish-addword", "--golden-source", golden,
        "--manifest", manifest, "--output", inventoryRoot, "--source-inventory", inventoryPath);
    Require(withoutEvidence.Exit == 2 && Code(withoutEvidence.Report) == "HWC1415" &&
        !File.Exists(Path.Combine(inventoryRoot, "studio.project.json")),
        "source inventory cannot be published without capture evidence");

    // Publication-time source evidence is checked against actual bytes and the full report projection.
    var proofRoot = Path.Combine(root, "source-proof");
    Directory.CreateDirectory(proofRoot);
    string FileHash(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    var modelFile = Path.Combine(proofRoot, "Model.cs");
    File.WriteAllText(modelFile, "class Model {}", new UTF8Encoding(false));
    var projectFile = Path.Combine(proofRoot, "Ref.csproj");
    File.WriteAllText(projectFile, "<Project />", new UTF8Encoding(false));
    var rootProjectFile = Path.Combine(proofRoot, "Root.csproj");
    File.WriteAllText(rootProjectFile, "<Project Sdk=\"Microsoft.NET.Sdk\" />", new UTF8Encoding(false));
    var rootProjectBytes = File.ReadAllBytes(rootProjectFile);
    var modelBytes = File.ReadAllBytes(modelFile);
    var fileRow = new { path = modelFile, sha256 = FileHash(modelBytes), length = modelBytes.Length };
    var capture = JsonSerializer.SerializeToUtf8Bytes(new {
        schema = "circuitweave.msbuild-source-byte-inventory.v1", project = rootProjectFile, projectSha256 = FileHash(rootProjectBytes),
        properties = new { Configuration = "Debug", TargetFramework = "net11.0", EnableInternalTestHooks = "true", DefineConstants = "DEBUG", LangVersion = "15.0" },
        files = new[] { new { path = modelFile, sha256 = FileHash(modelBytes), length = modelBytes.Length, status = "captured" } }
    });
    var graphBytes = JsonSerializer.SerializeToUtf8Bytes(new {
        schema = "hardwarebridge.msbuild-project-graph/v1", rootInventorySha256 = FileHash(capture),
        projects = new[] { new { project = projectFile, projectSha256 = FileHash(File.ReadAllBytes(projectFile)),
            properties = new { Configuration = "Debug", TargetFramework = "net11.0", DefineConstants = "DEBUG", LangVersion = "15.0" }, files = new[] { fileRow } } }
    });
    var location = new { file = modelFile, startLine = 1, startColumn = 7 };
    var coverage = new { inventory = "partial-semantic", hwir = "not-established" };
    var generatedText = "partial class Model {}";
    var generatedBytes = Encoding.UTF8.GetBytes(generatedText);
    var reportBytes = JsonSerializer.SerializeToUtf8Bytes(new {
        schema = "hardwarebridge.semantic-inventory/v1", disposition = "incomplete-unqualified",
        sourceInventorySha256 = FileHash(capture), projectGraphSha256 = FileHash(graphBytes), project = rootProjectFile,
        generatorProvenance = new { path = projectFile, sha256 = FileHash(File.ReadAllBytes(projectFile)), manifestSha256 = new string('a', 64), status = "opt-in-unqualified",
            generated = new[] { new { path = "Fixture/Model.g.cs", generator = "Fixture.Generator", hintName = "Model.g.cs", sha256 = FileHash(generatedBytes), text = generatedText } } },
        files = new[] { fileRow }, runtimeMetadataReferences = Array.Empty<object>(),
        types = new[] { new { symbol = "global::Model", assembly = "Fixture", kind = "Class", @namespace = "", containingType = (string?)null, coverage,
            declarations = new[] { new { location, memberIds = new[] { "F:Model.X" } } },
            members = new[] { new { id = "F:Model.X", kind = "Field", locations = new[] { location }, dependencies = Array.Empty<object>() } } } }
    });
    var checkedIndex = JsonSerializer.SerializeToUtf8Bytes(new {
        schema = "circuitweave.source-coverage-index/v1", disposition = "incomplete-unqualified", semanticReportSha256 = FileHash(reportBytes),
        project = rootProjectFile, configuration = "Debug", symbols = new[] { new { symbol = "global::Model", assembly = "Fixture", kind = "Class", @namespace = "", containingType = (string?)null, coverage,
            declarations = new[] { new { location, memberIds = new[] { "F:Model.X" } } },
            members = new[] { new { id = "F:Model.X", kind = "Field", locations = new[] { location }, observedDependencyCount = 0 } } } }
    });
    var summary = BridgeHwirModelInventory.Capture(checkedIndex);
    Require(summary.Types == 1 && summary.Classes == 1 && summary.Structs == 0 && summary.Declarations == 1 && summary.Members == 1,
        "HWIR bridge accounts for semantic source types, parts and members");
    void RefusesBridge(JsonNode input)
    {
        var data = Encoding.UTF8.GetBytes(input.ToJsonString());
        try { BridgeHwirModelInventory.Capture(data); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("HWIR bridge accepted inconsistent source inventory");
    }
    var allSourceKinds = JsonNode.Parse(Encoding.UTF8.GetString(checkedIndex))!;
    var kindRows = new JsonArray();
    kindRows.Add(allSourceKinds["symbols"]![0]!.DeepClone());
    foreach (var (kind, name) in new[] { ("Interface", "IFixture"), ("Enum", "FixtureEnum"), ("Delegate", "FixtureDelegate") })
    {
        var row = allSourceKinds["symbols"]![0]!.DeepClone();
        row!["symbol"] = "global::Fixture." + name;
        row["kind"] = kind;
        row["declarations"]![0]!["location"]!["file"] = "Fixture/" + name + ".cs";
        row["declarations"]![0]!["memberIds"] = new JsonArray();
        row["members"] = new JsonArray();
        kindRows.Add(row);
    }
    allSourceKinds["symbols"] = kindRows;
    var multiKindSummary = BridgeHwirModelInventory.Capture(Encoding.UTF8.GetBytes(allSourceKinds.ToJsonString()));
    Require(multiKindSummary.Types == 4 && multiKindSummary.Classes == 1 && multiKindSummary.Structs == 0 &&
        multiKindSummary.Interfaces == 1 && multiKindSummary.Enums == 1 && multiKindSummary.Delegates == 1,
        "HWIR bridge accounts for class, interface, enum and delegate source inventory kinds");
    var unsupportedBridgeKind = JsonNode.Parse(allSourceKinds.ToJsonString())!;
    unsupportedBridgeKind["symbols"]![1]!["kind"] = "UnknownTypeKind";
    RefusesBridge(unsupportedBridgeKind);
    var duplicateBridgeSymbol = JsonNode.Parse(checkedIndex)!;
    duplicateBridgeSymbol["symbols"]!.AsArray().Add(duplicateBridgeSymbol["symbols"]![0]!.DeepClone());
    RefusesBridge(duplicateBridgeSymbol);
    var wrongBridgeMember = JsonNode.Parse(checkedIndex)!;
    wrongBridgeMember["symbols"]![0]!["declarations"]![0]!["memberIds"]![0] = "F:Model.Missing";
    RefusesBridge(wrongBridgeMember);
    var badBridgeCoordinate = JsonNode.Parse(checkedIndex)!;
    badBridgeCoordinate["symbols"]![0]!["declarations"]![0]!["location"]!["startLine"] = 0;
    RefusesBridge(badBridgeCoordinate);
    var capturePath = Path.Combine(proofRoot, "capture.json"); var graphPath = Path.Combine(proofRoot, "graph.json");
    var reportPath = Path.Combine(proofRoot, "report.json"); var checkedIndexPath = Path.Combine(proofRoot, "index.json");
    var propsPath = Path.Combine(proofRoot, "import.props");
    File.WriteAllText(propsPath, "<Project />", new UTF8Encoding(false));
    var propsBytes = File.ReadAllBytes(propsPath);
    var importsPath = Path.Combine(proofRoot, "imports.json");
    var importsBytes = JsonSerializer.SerializeToUtf8Bytes(new {
        schema = "hardwarebridge.msbuild-import-inventory/v1", disposition = "evaluation-only-unqualified", project = rootProjectFile,
        configuration = "Debug", targetFramework = "net11.0", enableInternalTestHooks = "true", defineConstants = "DEBUG", langVersion = "15.0",
        compileFiles = new[] { modelFile }, files = new[] {
            new { path = rootProjectFile, length = rootProjectBytes.Length, sha256 = FileHash(rootProjectBytes) },
            new { path = propsPath, length = propsBytes.Length, sha256 = FileHash(propsBytes) } }
    });
    File.WriteAllBytes(importsPath, importsBytes);
    File.WriteAllBytes(capturePath, capture); File.WriteAllBytes(graphPath, graphBytes);
    File.WriteAllBytes(reportPath, reportBytes); File.WriteAllBytes(checkedIndexPath, checkedIndex);
    var referenceImport = JsonNode.Parse(importsBytes)!;
    referenceImport["project"] = projectFile;
    referenceImport["files"]![0]!["path"] = projectFile;
    referenceImport["files"]![0]!["length"] = new FileInfo(projectFile).Length;
    referenceImport["files"]![0]!["sha256"] = FileHash(File.ReadAllBytes(projectFile));
    var referenceProps = Path.Combine(proofRoot, "reference.props");
    File.WriteAllText(referenceProps, "<Project />", new UTF8Encoding(false));
    var referencePropsBytes = File.ReadAllBytes(referenceProps);
    ((JsonArray)referenceImport["files"]!).Add(new JsonObject { ["path"] = referenceProps,
        ["length"] = referencePropsBytes.Length, ["sha256"] = FileHash(referencePropsBytes) });
    var importGraph = new JsonObject
    {
        ["schema"] = "hardwarebridge.msbuild-import-graph/v1", ["disposition"] = "independent-evaluations-unqualified",
        ["projectGraphSha256"] = FileHash(graphBytes), ["root"] = JsonNode.Parse(importsBytes),
        ["projects"] = new JsonArray(referenceImport)
    };
    var importGraphPath = Path.Combine(proofRoot, "import-graph.json");
    File.WriteAllText(importGraphPath, importGraph.ToJsonString());
    var graphWorkspace = Path.Combine(proofRoot, "graph-workspace"); Directory.CreateDirectory(graphWorkspace);
    var graphArgs = new[] { "studio", "publish-addword", "--golden-source", golden, "--manifest", manifest, "--output", graphWorkspace,
        "--source-inventory", checkedIndexPath, "--inventory-report", reportPath, "--source-capture", capturePath, "--project-graph", graphPath, "--msbuild-imports", importGraphPath };
    Require((await Run(graphArgs)).Exit == 0, "independently evaluated root and referenced import graph publishes");
    var graphPointer = Path.Combine(graphWorkspace, "studio.project.json");
    var graphPointerBytes = File.ReadAllBytes(graphPointer);
    File.AppendAllText(referenceProps, " ");
    Require((await Run(graphArgs)).Exit == 2 && File.ReadAllBytes(graphPointer).SequenceEqual(graphPointerBytes),
        "changed referenced-project import cannot replace publication");
    File.WriteAllBytes(referenceProps, referencePropsBytes);
    importGraph["projects"]![0]!["defineConstants"] = "MUTATED";
    File.WriteAllText(importGraphPath, importGraph.ToJsonString());
    Require((await Run(graphArgs)).Exit == 2 && File.ReadAllBytes(graphPointer).SequenceEqual(graphPointerBytes),
        "reference property mismatch cannot replace import graph publication");
    importGraph["projects"]![0]!["defineConstants"] = "DEBUG";
    importGraph["projects"] = new JsonArray();
    File.WriteAllText(importGraphPath, importGraph.ToJsonString());
    Require((await Run(graphArgs)).Exit == 2 && File.ReadAllBytes(graphPointer).SequenceEqual(graphPointerBytes),
        "missing reference import evaluation cannot replace publication");
    var proofWorkspace = Path.Combine(proofRoot, "workspace"); Directory.CreateDirectory(proofWorkspace);
    var proofArgs = new[] { "studio", "publish-addword", "--golden-source", golden, "--manifest", manifest, "--output", proofWorkspace,
        "--source-inventory", checkedIndexPath, "--inventory-report", reportPath, "--source-capture", capturePath, "--project-graph", graphPath, "--msbuild-imports", importsPath };
    var proofResult = await Run(proofArgs);
    Require(proofResult.Exit == 0, "consistent source evidence publishes");
    var proofPointer = Path.Combine(proofWorkspace, "studio.project.json"); var proofPointerBytes = File.ReadAllBytes(proofPointer);
    using (var proofManifest = JsonDocument.Parse(proofPointerBytes))
    {
        var item = proofManifest.RootElement.GetProperty("artifacts").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "sourceInventory");
        var file = Path.Combine(proofWorkspace, item.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar));
        using var recorded = JsonDocument.Parse(File.ReadAllBytes(file));
        Require(recorded.RootElement.GetProperty("captureVerification").GetProperty("status").GetString() == "producer-reported-listed-inputs-match",
            "publication records narrow producer-reported scope");
        var bridgeInventory = recorded.RootElement.GetProperty("bridgeModelInventory");
        Require(bridgeInventory.GetProperty("types").GetInt32() == 1 && bridgeInventory.GetProperty("declarations").GetInt32() == 1 &&
            bridgeInventory.GetProperty("sourceIndexSha256").GetString() == FileHash(checkedIndex) &&
            bridgeInventory.GetProperty("disposition").GetString() == "source-only-unqualified",
            "published complete source-index projection passed the HWIR bridge as unqualified metadata");
        Require(recorded.RootElement.GetProperty("captureVerification").GetProperty("rootProject").GetString() == "matched",
            "root project identity was checked independently of referenced projects");
        Require(recorded.RootElement.GetProperty("captureVerification").GetProperty("checkedImports").GetInt32() == 2 &&
            recorded.RootElement.GetProperty("captureVerification").GetProperty("importInventorySha256").GetString() == FileHash(importsBytes),
            "producer records checked import count and report identity");
        Require(recorded.RootElement.GetProperty("generatedSourceFiles").GetArrayLength() == 1 &&
            recorded.RootElement.GetProperty("generatedSourceFiles")[0].GetProperty("sha256").GetString() == FileHash(generatedBytes),
            "generated source identity comes from checked semantic report");
        var generatedArtifact = proofManifest.RootElement.GetProperty("artifacts").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "capturedSources");
        using var sourceBundle = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(proofWorkspace,
            generatedArtifact.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar))));
        Require(sourceBundle.RootElement.GetProperty("generatedFiles")[0].GetProperty("bytes").GetBytesFromBase64().SequenceEqual(generatedBytes),
            "generated source bytes are exported from report, not read as a path");
    }
    var forgedReport = JsonNode.Parse(reportBytes)!;
    forgedReport["generatorProvenance"]!["generated"]![0]!["text"] = "different source";
    var forgedBytes = Encoding.UTF8.GetBytes(forgedReport.ToJsonString());
    var forgedIndex = JsonNode.Parse(checkedIndex)!;
    forgedIndex["semanticReportSha256"] = FileHash(forgedBytes);
    File.WriteAllBytes(reportPath, forgedBytes); File.WriteAllText(checkedIndexPath, forgedIndex.ToJsonString());
    Require((await Run(proofArgs)).Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "generated text mismatch is refused even when report digest is updated");
    File.WriteAllBytes(reportPath, reportBytes); File.WriteAllBytes(checkedIndexPath, checkedIndex);
    File.AppendAllText(propsPath, " ");
    Require((await Run(proofArgs)).Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "changed import cannot replace published snapshot");
    File.WriteAllBytes(propsPath, propsBytes);
    var alteredImports = JsonNode.Parse(importsBytes)!;
    alteredImports["compileFiles"]![0] = Path.Combine(proofRoot, "unknown.cs");
    File.WriteAllText(importsPath, alteredImports.ToJsonString());
    Require((await Run(proofArgs)).Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "different evaluated Compile set cannot replace published snapshot");
    File.WriteAllBytes(importsPath, importsBytes);
    File.AppendAllText(rootProjectFile, " ");
    Require((await Run(proofArgs)).Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "changed root project cannot replace a published snapshot");
    File.WriteAllBytes(rootProjectFile, rootProjectBytes);
    File.AppendAllText(modelFile, " ");
    var staleSourcePublication = await Run(proofArgs);
    Require(staleSourcePublication.Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "stale captured source cannot change manifest");
    File.WriteAllBytes(modelFile, modelBytes);
    var alteredIndex = JsonNode.Parse(checkedIndex)!;
    alteredIndex["symbols"]![0]!["members"]![0]!["observedDependencyCount"] = 99;
    File.WriteAllText(checkedIndexPath, alteredIndex.ToJsonString());
    var dishonestProjection = await Run(proofArgs);
    Require(dishonestProjection.Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "altered index cannot borrow the report digest");
    File.WriteAllBytes(checkedIndexPath, checkedIndex);
    File.Delete(projectFile);
    Require((await Run(proofArgs)).Exit == 2 && File.ReadAllBytes(proofPointer).SequenceEqual(proofPointerBytes),
        "missing referenced project cannot change manifest");

    var subManifestPath = Path.Combine(root, "subword-bindings.json");
    var subManifest = JsonNode.Parse(File.ReadAllText(manifest))!;
    var subEntry = subManifest["bindings"]![0]!;
    subEntry["bindingId"] = "hybridcpu.scalar.subword.v1";
    subEntry["source"]!["member"] = "SubWord";
    subEntry["hardware"]!["moduleName"] = "scalar_subw";
    subEntry["hardware"]!["semanticId"] = "scalar.subw.signextend32.wrap.v1";
    File.WriteAllText(subManifestPath, subManifest.ToJsonString());
    var subRoot = Path.Combine(root, "studio-subword"); Directory.CreateDirectory(subRoot);
    var subArgs = new[] { "studio", "publish-subword", "--golden-source", golden,
        "--manifest", subManifestPath, "--output", subRoot };
    var subPublished = await Run(subArgs);
    Require(subPublished.Exit == 0 && Status(subPublished.Report) == "candidateOnly", "SubWord publication succeeds");
    var subPointer = Path.Combine(subRoot, "studio.project.json"); var subPointerBytes = File.ReadAllBytes(subPointer);
    using (var subProject = JsonDocument.Parse(subPointerBytes))
    {
        Require(subProject.RootElement.GetProperty("projectId").GetString() == "hybridcpu-subword", "separate SubWord project identity");
        var subHwir = subProject.RootElement.GetProperty("artifacts").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "hardwareIr");
        using var subDesign = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(subRoot,
            subHwir.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar))));
        var top = subDesign.RootElement;
        Require(top.GetProperty("topModule").GetString() == "scalar_subw" &&
            top.GetProperty("modules")[0].GetProperty("nodes").EnumerateArray().Any(n => n.TryGetProperty("opcode", out var op) && op.GetString() == "sub"),
            "SubWord HWIR contains source-derived subtraction");
    }
    var subReplay = await Run(subArgs);
    Require(subReplay.Exit == 0 && File.ReadAllBytes(subPointer).SequenceEqual(subPointerBytes), "SubWord publication deterministic");
    var crossBinding = await Run("studio", "publish-subword", "--golden-source", golden,
        "--manifest", manifest, "--output", subRoot);
    Require(crossBinding.Exit == 2 && File.ReadAllBytes(subPointer).SequenceEqual(subPointerBytes), "AddWord binding cannot stand in for SubWord");
    var wrongSubSource = await Run("studio", "publish-subword", "--golden-source", changed,
        "--manifest", subManifestPath, "--output", subRoot);
    Require(wrongSubSource.Exit == 2 && Code(wrongSubSource.Report) == "HWG0601" && File.ReadAllBytes(subPointer).SequenceEqual(subPointerBytes),
        "stale SubWord source cannot change manifest");

    var multiplyManifestPath = Path.Combine(root, "multiplyword-bindings.json");
    var multiplyManifest = JsonNode.Parse(File.ReadAllText(manifest))!;
    var multiplyEntry = multiplyManifest["bindings"]![0]!;
    multiplyEntry["bindingId"] = "hybridcpu.scalar.multiplyword.v1";
    multiplyEntry["source"]!["member"] = "MultiplyWord";
    multiplyEntry["hardware"]!["moduleName"] = "scalar_mulw";
    multiplyEntry["hardware"]!["semanticId"] = "scalar.mulw.signextend32.wrap.v1";
    File.WriteAllText(multiplyManifestPath, multiplyManifest.ToJsonString());
    var multiplyRoot = Path.Combine(root, "studio-multiplyword"); Directory.CreateDirectory(multiplyRoot);
    var multiplyArgs = new[] { "studio", "publish-multiplyword", "--golden-source", golden,
        "--manifest", multiplyManifestPath, "--output", multiplyRoot };
    var multiplyPublished = await Run(multiplyArgs);
    Require(multiplyPublished.Exit == 0 && Status(multiplyPublished.Report) == "candidateOnly", "MultiplyWord publication succeeds: " + multiplyPublished.Report);
    var multiplyPointer = Path.Combine(multiplyRoot, "studio.project.json");
    var multiplyPointerBytes = File.ReadAllBytes(multiplyPointer);
    using (var project = JsonDocument.Parse(multiplyPointerBytes))
    {
        Require(project.RootElement.GetProperty("projectId").GetString() == "hybridcpu-multiplyword", "separate MultiplyWord project identity");
        var multiplyArtifact = project.RootElement.GetProperty("artifacts").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "hardwareIr");
        using var design = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(multiplyRoot,
            multiplyArtifact.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar))));
        Require(design.RootElement.GetProperty("topModule").GetString() == "scalar_mulw" &&
            design.RootElement.GetProperty("modules")[0].GetProperty("nodes").EnumerateArray().Any(n => n.TryGetProperty("opcode", out var op) && op.GetString() == "mul"), "MultiplyWord HWIR contains multiplication");
    }
    Require((await Run(multiplyArgs)).Exit == 0 && File.ReadAllBytes(multiplyPointer).SequenceEqual(multiplyPointerBytes), "MultiplyWord publication deterministic");
    Require((await Run("studio", "publish-multiplyword", "--golden-source", changed, "--manifest", multiplyManifestPath, "--output", multiplyRoot)).Exit == 2 &&
        File.ReadAllBytes(multiplyPointer).SequenceEqual(multiplyPointerBytes), "stale MultiplyWord source cannot replace manifest");

    var blocked = Path.Combine(root, "blocked.json");
    var blockedJson = JsonNode.Parse(File.ReadAllText(manifest))!;
    blockedJson["bindings"]![0]!["status"] = "blocked";
    blockedJson["bindings"]![0]!["blockReason"] = "Not qualified";
    File.WriteAllText(blocked, blockedJson.ToJsonString());
    var blockedResult = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", blocked, "--output", root);
    Require(blockedResult.Exit == 2 && Code(blockedResult.Report) == "HWC1405",
        "Blocked selector must be refused");
    var blockedPublication = await Run("studio", "publish-addword", "--golden-source", golden,
        "--manifest", blocked, "--output", studioRoot);
    Require(blockedPublication.Exit == 2 && Code(blockedPublication.Report) == "HWC1405" &&
        File.ReadAllBytes(studioManifest).SequenceEqual(initialManifest),
        "blocked binding cannot replace Studio manifest");

    var corrupt = Path.Combine(root, "corrupt.json");
    File.WriteAllText(corrupt, "{ \"schemaVersion\": ");
    var badManifest = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", corrupt, "--output", root);
    Require(badManifest.Exit == 2 && Code(badManifest.Report) == "HWB0100",
        "Corrupt manifest must be refused by strict codec");

    var absentWorkspace = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", manifest, "--output", Path.Combine(root, "does-not-exist"));
    Require(absentWorkspace.Exit == 2 && Code(absentWorkspace.Report) == "HWC1403",
        "Missing output workspace must be refused");

    var wrongHashArtifact = Path.Combine(root, "wrong-hwir-hash.json");
    var changedHash = JsonNode.Parse(File.ReadAllText(artifact))!;
    changedHash["hwirSha256"] = new string('0', 64);
    File.WriteAllText(wrongHashArtifact, changedHash.ToJsonString());
    var wrongDigest = await Run("hwir", "validate", wrongHashArtifact);
    Require(wrongDigest.Exit == 2 && Code(wrongDigest.Report) == "HWC1407",
        "Tampered HWIR digest must be refused");

    var wrongOpArtifact = Path.Combine(root, "wrong-op.json");
    var changedOp = JsonNode.Parse(File.ReadAllText(artifact))!;
    changedOp["hwir"]!["nodes"]![0]!["opcode"] = "invented_opcode";
    File.WriteAllText(wrongOpArtifact, changedOp.ToJsonString());
    var wrongOp = await Run("hwir", "validate", wrongOpArtifact);
    Require(wrongOp.Exit == 2 && Code(wrongOp.Report) == "HWI0205",
        "Unsupported mutated operation must fail actual scalar validator");

    var extraField = Path.Combine(root, "extra-field.json");
    var unknown = JsonNode.Parse(File.ReadAllText(artifact))!;
    unknown["acceptedRtl"] = true;
    File.WriteAllText(extraField, unknown.ToJsonString());
    var extra = await Run("hwir", "inspect", extraField);
    Require(extra.Exit == 2 && Code(extra.Report) == "HWC1406",
        "Unknown artifact field cannot promote candidate");

    var malformed = await Run("hwir", "validate", corrupt);
    Require(malformed.Exit == 2 && Code(malformed.Report) == "HWC1406",
        "Malformed HWIR JSON must be refused");

    var duplicate = await Run("candidate", "addword", "--manifest", manifest,
        "--manifest", manifest, "--output", root);
    Require(duplicate.Exit == 2 && Code(duplicate.Report) == "HWC1402",
        "Duplicate options must fail closed");


    // A strict v0.2 authoring manifest can optionally carry source/symbol pins.
    // They must match the *actual* Golden AST projection and selected symbol.
    var pinsOkFile = Path.Combine(root, "pins-ok.json");
    var pinsOk = JsonNode.Parse(File.ReadAllText(manifest))!;
    pinsOk["bindings"]![0]!["source"]!["sourceDigest"] =
        digests.GetProperty("projectionSourceSha256").GetString();
    pinsOk["bindings"]![0]!["source"]!["symbolDigest"] =
        digests.GetProperty("selectedSymbolSha256").GetString();
    File.WriteAllText(pinsOkFile, pinsOk.ToJsonString());
    var pinnedValid = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", pinsOkFile, "--output", root);
    Require(pinnedValid.Exit == 0 && Code(pinnedValid.Report) == "HWC1401",
        "Correct explicit source/symbol digests must be admitted as a new candidate");

    var staleSourceFile = Path.Combine(root, "stale-source-pin.json");
    var staleSource = JsonNode.Parse(File.ReadAllText(pinsOkFile))!;
    staleSource["bindings"]![0]!["source"]!["sourceDigest"] = new string('0', 64);
    File.WriteAllText(staleSourceFile, staleSource.ToJsonString());
    var beforeStale = Directory.GetFiles(root).Length;
    var staleSourceReply = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", staleSourceFile, "--output", root);
    Require(staleSourceReply.Exit == 2 && Code(staleSourceReply.Report) == "HWC1411" &&
        Directory.GetFiles(root).Length == beforeStale,
        "Stale optional source digest must refuse with no output artifacts");

    var staleSymbolFile = Path.Combine(root, "stale-symbol-pin.json");
    var staleSymbol = JsonNode.Parse(File.ReadAllText(pinsOkFile))!;
    staleSymbol["bindings"]![0]!["source"]!["symbolDigest"] = new string('f', 64);
    File.WriteAllText(staleSymbolFile, staleSymbol.ToJsonString());
    var staleSymbolReply = await Run("candidate", "addword", "--golden-source", golden,
        "--manifest", staleSymbolFile, "--output", root);
    Require(staleSymbolReply.Exit == 2 && Code(staleSymbolReply.Report) == "HWC1411",
        "Stale optional symbol digest must not be silently overwritten");

    var forgedSourceFile = Path.Combine(root, "forged-source-hash.json");
    var forgedSource = JsonNode.Parse(File.ReadAllText(artifact))!;
    forgedSource["sourceSha256"] = new string('c', 64);
    File.WriteAllText(forgedSourceFile, forgedSource.ToJsonString());
    var forgedSourceReply = await Run("hwir", "validate", forgedSourceFile);
    Require(forgedSourceReply.Exit == 2 && Code(forgedSourceReply.Report) == "HWC1406",
        "An import cannot claim a different original source SHA-256");

    var forgedSemanticFile = Path.Combine(root, "forged-semantic.json");
    var forgedSemantic = JsonNode.Parse(File.ReadAllText(artifact))!;
    forgedSemantic["hwir"]!["contract"]!["semanticId"] = "some.other.scalar.v1";
    forgedSemantic["hwirSha256"] = ScalarDigestFromArtifact(forgedSemantic);
    File.WriteAllText(forgedSemanticFile, forgedSemantic.ToJsonString());
    var forgedSemanticReply = await Run("hwir", "validate", forgedSemanticFile);
    Require(forgedSemanticReply.Exit == 2 && Code(forgedSemanticReply.Report) == "HWC1412",
        "Different semantic ID must refuse even with a valid recomputed scalar digest");

    var forgedArithmeticFile = Path.Combine(root, "forged-arithmetic.json");
    var forgedArithmetic = JsonNode.Parse(File.ReadAllText(artifact))!;
    var addNode = forgedArithmetic["hwir"]!["nodes"]!.AsArray()
        .Single(n => n!["opcode"]?.GetValue<string>() == "add")!;
    addNode["opcode"] = "sub"; // legal scalar operation, wrong AddWord semantics
    forgedArithmetic["hwirSha256"] = ScalarDigestFromArtifact(forgedArithmetic);
    File.WriteAllText(forgedArithmeticFile, forgedArithmetic.ToJsonString());
    var forgedArithmeticReply = await Run("hwir", "validate", forgedArithmeticFile);
    Require(forgedArithmeticReply.Exit == 2 && Code(forgedArithmeticReply.Report) == "HWC1412",
        "A different valid scalar arithmetic graph cannot impersonate pinned AddWord");

    var contradictoryFieldsFile = Path.Combine(root, "contradictory-node.json");
    var contradictory = JsonNode.Parse(File.ReadAllText(artifact))!;
    contradictory["hwir"]!["nodes"]![0]!["outputPort"] = "result";
    File.WriteAllText(contradictoryFieldsFile, contradictory.ToJsonString());
    var contradictoryReply = await Run("hwir", "inspect", contradictoryFieldsFile);
    Require(contradictoryReply.Exit == 2 && Code(contradictoryReply.Report) == "HWC1406",
        "Discriminator node branches must not silently ignore contradictory fields");

    var oversizedSourceFile = Path.Combine(root, "oversized-source.txt");
    File.WriteAllBytes(oversizedSourceFile, new byte[2 * 1024 * 1024 + 1]);
    var oversizedSourceReply = await Run("candidate", "addword", "--golden-source", oversizedSourceFile,
        "--manifest", manifest, "--output", root);
    Require(oversizedSourceReply.Exit == 2 && Code(oversizedSourceReply.Report) == "HWC1404",
        "Source inputs must respect the actual bounded byte limit");

    var oversizedArtifactFile = Path.Combine(root, "oversized-artifact.json");
    File.WriteAllBytes(oversizedArtifactFile, new byte[256 * 1024 + 1]);
    var oversizedArtifactReply = await Run("hwir", "validate", oversizedArtifactFile);
    Require(oversizedArtifactReply.Exit == 2 && Code(oversizedArtifactReply.Report) == "HWC1404",
        "HWIR artifact parser must be strictly bounded before JSON deserialization");

    var outputLock = Path.Combine(root, ".cw-p14.lock");
    File.WriteAllText(outputLock, "held");
    var lockedReply = await Run(cmd);
    Require(lockedReply.Exit == 2 && Code(lockedReply.Report) == "HWC1403" &&
        File.ReadAllText(outputLock) == "held",
        "Existing workspace lock must refuse without clobbering the lock owner");
    File.Delete(outputLock);

    if (!OperatingSystem.IsWindows())
    {
        var linkedOutput = Path.Combine(root, "linked-output");
        Directory.CreateSymbolicLink(linkedOutput, root);
        var linkedReply = await Run("candidate", "addword", "--golden-source", golden,
            "--manifest", manifest, "--output", linkedOutput);
        Require(linkedReply.Exit == 2 && Code(linkedReply.Report) == "HWC1403",
            "Symlinked workspace root must not admit output writes");
        Directory.Delete(linkedOutput);

        var linkedInput = Path.Combine(root, "linked-source.txt");
        File.CreateSymbolicLink(linkedInput, golden);
        var inputLinkReply = await Run("candidate", "addword", "--golden-source", linkedInput,
            "--manifest", manifest, "--output", root);
        Require(inputLinkReply.Exit == 2 && Code(inputLinkReply.Report) == "HWC1403",
            "Symlinked source cannot silently bypass the exact file policy");
        File.Delete(linkedInput);
    }

    var unsupported = await Run("rtl", "emit", "--simulate-tool-exit", "1");
    Require(unsupported.Exit == 2 && Code(unsupported.Report) == "HWC1400",
        "No simulated tool success/failure is allowed to stand in for real backend");
    var unsupportedHwir = await Run("hwir", "emit", artifact);
    Require(unsupportedHwir.Exit == 2 && Code(unsupportedHwir.Report) == "HWC1400",
        "Generic HWIR/RTL emit is not available");

    Console.WriteLine("P14 bounded CLI candidate positive/negative/mutation/deterministic smoke PASS; " +
        "no RTL, no tools executed, no independent equivalence.");
}
finally
{
    Directory.Delete(root, recursive: true);
}


