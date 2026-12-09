using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

if (args.Length != 0)
{
    if (args.Length != 3 || args[0] != "producer-verification")
        throw new ArgumentException("Use no arguments for fixtures, or producer-verification <HB-receipt.json> <capture-root>.");
    VerifyHardwareBridgeReceipt(args[1], args[2]);
    return;
}

Case positive = Make();
Require(Read(positive, out CSharpHlsSameRunTargetInputsResultV1? accepted, out string error), "positive fixture refused: " + error);
Require(accepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", CscAnalyzerRootCount: 1, CscRootsMatchedByBytes: 1,
    TargetAnalyzerImageCount: 1, AnalyzerDependencyImageCount: 1, TargetsCompletedBeforeCsc: true }, "positive result scope mismatch");
Case reversed = Make(observation =>
{
    JsonArray targets = observation["targets"]!.AsArray();
    JsonNode? first = targets[0]!.DeepClone(); targets[0] = targets[1]!.DeepClone(); targets[1] = first;
    targets[0]!["startSequence"] = 1; targets[0]!["completionSequence"] = 2;
    targets[1]!["startSequence"] = 3; targets[1]!["completionSequence"] = 4;
});
Require(Read(reversed, out CSharpHlsSameRunTargetInputsResultV1? reverseAccepted, out string reverseError), "observed reverse target order refused: " + reverseError);
Require(reverseAccepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", TargetsCompletedBeforeCsc: true }, "reverse-order result scope mismatch");

ExpectRefusal("legacy v5 run manifest", Make(manifestSchema: "circuitweave.8080-captured-run/v5"));
ExpectRefusal("target failure", Make(observation => observation["targets"]![1]!["result"] = "Failure"));
ExpectRefusal("nonzero target exit", Make(observation => observation["targets"]![1]!["exitCode"] = 1));
ExpectRefusal("nonzero Csc child exit", Make(observation => observation["cscInvocation"]!["childExitCode"] = 1));
ExpectRefusal("missing analyzer output", Make(observation => observation["targets"]![1]!["items"]!.AsArray().RemoveAt(0)));
ExpectRefusal("missing target output record", Make(observation => observation["targets"]![1]!.AsObject().Remove("items")));
ExpectRefusal("missing target", Make(observation => observation["targets"]!.AsArray().RemoveAt(0)));
ExpectRefusal("duplicate target", Make(observation => observation["targets"]![1]!["name"] = "ResolveTargetingPackAssets"));
ExpectRefusal("target execution order", Make(observation =>
{
    JsonArray targets = observation["targets"]!.AsArray();
    JsonNode? first = targets[0]!.DeepClone(); targets[0] = targets[1]!.DeepClone(); targets[1] = first;
}));
ExpectRefusal("overlapping target sequence", Make(observation => observation["targets"]![1]!["startSequence"] = 2));
ExpectRefusal("Csc before targets", Make(observation => observation["cscInvocation"]!["startSequence"] = 4));
ExpectRefusal("wrong node key", Make(observation => observation["cscInvocation"]!["nodeKey"] = "other-node"));
ExpectRefusal("wrong observed PID", Make(observation => observation["cscInvocation"]!["pid"] = 4243));
ExpectRefusal("bundle path traversal", Make(observation => observation["targets"]![1]!["items"]![0]!["capturedPath"] = "../escape.dll"));
ExpectRefusal("captured image bytes mutated", Make(mutateCapturedAnalyzer: true));
ExpectRefusal("target capture not pinned by final manifest", Make(mutateManifestTargetPin: true));
ExpectRefusal("missing final manifest Csc artifact", Make(omitManifestCscPin: true));
ExpectRefusal("mismatched final manifest Csc artifact", Make(mutateManifestCscPin: true));
ExpectRefusal("Csc analyzer bytes mismatch", Make(mutateCscAnalyzer: true));

Case v7 = Make();
byte[] runtimeImage = File.ReadAllBytes(typeof(CSharpHlsSameRunTargetInputsV1Reader).Assembly.Location);
string runtimeImageIdentity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(runtimeImage);
string runtimeImageSha = Sha(runtimeImage);
string runtimeObservationPath = "C:/sandbox/sdk/Roslyn/bincore/CircuitWeave.Cli.dll";
byte[] loadObservation = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.csc-managed-assembly-load-observation/v3", qualification = "DiagnosticOnly",
    hashScope = "FileBytesHashed", terminal = new { @event = "ProcessExit", environmentExitCodeAtEvent = 0 },
    processId = 4242, processPath = "C:/sandbox/sdk/Roslyn/bincore/csc.exe", commandLine = "csc.exe /noconfig @response.rsp",
    assemblyCount = 1, maximumAssemblyCount = 4096, truncated = false,
    assemblies = new[] { new { identity = runtimeImageIdentity, location = runtimeObservationPath,
        fileByteLength = runtimeImage.Length, fileSha256 = runtimeImageSha, fileCaptureStatus = "FileBytesHashed", loadContextName = "Default" } },
    binderEvents = Array.Empty<object>(), binderEventsTruncated = false
});
string loadObservationSha = Sha(loadObservation);
byte[] runtimeBundle = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.8080-csc-runtime-image-bundle/v1", qualification = "DiagnosticOnly", admission = "NotAdmitted",
    runId = "fixture-run", processId = 4242, loadObservationSha256 = loadObservationSha,
    images = new[] { new { identity = runtimeImageIdentity, observedPath = runtimeObservationPath,
        relativePath = "images/runtime-0000.dll", byteLength = runtimeImage.Length, sha256 = runtimeImageSha } }
});
byte[] runtimeJoin = MakeRuntimeJoin(loadObservationSha, 4242);
JsonObject v7Manifest = JsonNode.Parse(v7.Manifest)!.AsObject();
v7Manifest["schema"] = "circuitweave.8080-captured-run/v7";
v7Manifest["cscManagedAssemblyLoadObservation"] = new JsonObject
{
    ["path"] = "csc-managed-assembly-load-observation.json", ["sha256"] = loadObservationSha,
    ["bytes"] = loadObservation.Length, ["processId"] = 4242
};
v7Manifest["cscRuntimeLoadJoin"] = new JsonObject
{
    ["path"] = "csc-runtime-load-join.json", ["sha256"] = Sha(runtimeJoin),
    ["bytes"] = runtimeJoin.Length, ["status"] = "DiagnosticOnly"
};
v7Manifest["cscRuntimeImageBundle"] = Artifact("csc-runtime-image-bundle/manifest.json", runtimeBundle);
foreach (string field in new[] { "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt", "buildRequest",
    "sdkProjectCaptureObservation", "sdkProjectCaptureRequest", "buildLog", "cscCommand", "cscArgv", "cscAnalyzerCrosswalk",
    "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly", "cscLaunchObservationLog",
    "cscLaunchResponse", "generatorObservation", "generatedOutputCapture", "buildReceipt", "compiledAssembly", "roslynResult", "candidateHandoff" })
    if (!v7Manifest.ContainsKey(field)) v7Manifest[field] = null;
byte[] v7ManifestBytes = JsonSerializer.SerializeToUtf8Bytes(v7Manifest);
var v7Pins = v7.Pins with { RunManifestSha256 = Sha(v7ManifestBytes), RunManifestByteLength = v7ManifestBytes.Length };
var runtimeImages = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
    { ["images/runtime-0000.dll"] = runtimeImage };
Require(CSharpHlsSameRunTargetInputsV1Reader.TryReadV2(v7ManifestBytes, v7.Project, v7.Assets, v7.Csc,
    v7.Target, runtimeBundle, loadObservation, runtimeJoin, v7.Images, runtimeImages, v7Pins,
    out CSharpHlsSameRunTargetInputsResultV1? v7Accepted, out string v7Error), "v7 same-run reader refused exact bundle: " + v7Error);
Require(v7Accepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", CscAnalyzerRootCount: 1, CscRootsMatchedByBytes: 1 },
    "v7 same-run reader upgraded qualification or changed Csc/root joins");
Require(!CSharpHlsSameRunTargetInputsV1Reader.TryRead(v7ManifestBytes, v7.Project, v7.Assets, v7.Csc,
    v7.Target, v7.Images, v7Pins, out _, out _), "v1 same-run reader accepted v7 manifest");
Require(!CSharpHlsSameRunTargetInputsV1Reader.TryReadV2(v7ManifestBytes, v7.Project, v7.Assets, v7.Csc,
    v7.Target, runtimeBundle, loadObservation, runtimeJoin, v7.Images, new Dictionary<string, ReadOnlyMemory<byte>>(),
    v7Pins, out _, out _), "v7 same-run reader accepted missing runtime image");

// Additive v3 reader fixture: same pinned v7/runtime bundle, v2 sidecar, and exact final Analyzer ↔ Csc match.
JsonObject v2Target = JsonNode.Parse(v7.Target)!.AsObject();
v2Target["schema"] = "circuitweave.csharp-hls-csc-target-input-capture/v2";
JsonArray v2Targets = v2Target["targets"]!.AsArray();
JsonObject finalItem = JsonNode.Parse(v2Targets[1]!["items"]![0]!.ToJsonString())!.AsObject();
finalItem["capturedPath"] = "final/Fixture.Generator.dll";
finalItem["nuGetPackageId"] = "Fixture.Generator";
finalItem["nuGetPackageVersion"] = "1.0.0";
v2Targets.Add(new JsonObject { ["name"] = "BeforeCoreCompile", ["startSequence"] = 5, ["completionSequence"] = 6,
    ["result"] = "Success", ["exitCode"] = 0, ["outputsComplete"] = true, ["items"] = new JsonArray(finalItem) });
v2Target["cscInvocation"]!["startSequence"] = 7;
v2Target["analyzerRootCrosswalk"] = new JsonObject
{
    ["schema"] = "circuitweave.hardwarebridge.csc-final-analyzer-root-crosswalk/v1",
    ["qualification"] = "DiagnosticOnly", ["admission"] = "NotAdmitted", ["coverage"] = "Complete",
    ["cscAnalyzerRootCount"] = 1, ["finalAnalyzerItemCount"] = 1, ["matchedRootCount"] = 1,
    ["missingRootCount"] = 0, ["extraFinalAnalyzerItemCount"] = 0,
    ["dependencyClosure"] = "NotEstablished", ["sdkClosureComplete"] = false,
    ["rows"] = new JsonArray(new JsonObject
    {
        ["cscRootPath"] = "C:/fixture/Fixture.Generator.dll", ["cscRootByteLength"] = 4,
        ["cscRootSha256"] = Sha(new byte[] { 1, 2, 3, 4 }), ["finalAnalyzerItemMatchCount"] = 1,
        ["status"] = "Complete", ["finalAnalyzerItem"] = finalItem.DeepClone()
    })
};
byte[] v2TargetBytes = JsonSerializer.SerializeToUtf8Bytes(v2Target);
JsonObject v2Manifest = JsonNode.Parse(v7ManifestBytes)!.AsObject();
v2Manifest["cscTargetInputCapture"] = Artifact("csc-target-input-capture.json", v2TargetBytes);
byte[] v2ManifestBytes = JsonSerializer.SerializeToUtf8Bytes(v2Manifest);
var v2Pins = v7Pins with { RunManifestSha256 = Sha(v2ManifestBytes), RunManifestByteLength = v2ManifestBytes.Length,
    TargetInputCaptureSha256 = Sha(v2TargetBytes), TargetInputCaptureByteLength = v2TargetBytes.Length };
Dictionary<string, ReadOnlyMemory<byte>> v2Images = new(v7.Images, StringComparer.Ordinal)
    { ["final/Fixture.Generator.dll"] = new byte[] { 1, 2, 3, 4 } };
Require(CSharpHlsSameRunTargetInputsV1Reader.TryReadV3(v2ManifestBytes, v7.Project, v7.Assets, v7.Csc,
    v2TargetBytes, runtimeBundle, loadObservation, runtimeJoin, v2Images, runtimeImages, v2Pins,
    out CSharpHlsSameRunTargetInputsResultV1? v3Accepted, out string v3Error), "v3 same-run reader refused exact final Analyzer crosswalk: " + v3Error);
Require(v3Accepted is { Qualification: "DiagnosticOnly", Admission: "NotAdmitted", FinalAnalyzerItemCount: 1,
    CscRootsMatchedFinalAnalyzerItems: 1, FinalAnalyzerItemCoverage: "Complete" }, "v3 reader did not report diagnostic-only exact crosswalk");
JsonObject badCrosswalk = JsonNode.Parse(v2TargetBytes)!.AsObject();
badCrosswalk["analyzerRootCrosswalk"]!["matchedRootCount"] = 0;
byte[] badCrosswalkBytes = JsonSerializer.SerializeToUtf8Bytes(badCrosswalk);
JsonObject badManifest = JsonNode.Parse(v2ManifestBytes)!.AsObject();
badManifest["cscTargetInputCapture"] = Artifact("csc-target-input-capture.json", badCrosswalkBytes);
byte[] badManifestBytes = JsonSerializer.SerializeToUtf8Bytes(badManifest);
var badPins = v2Pins with { RunManifestSha256 = Sha(badManifestBytes), RunManifestByteLength = badManifestBytes.Length,
    TargetInputCaptureSha256 = Sha(badCrosswalkBytes), TargetInputCaptureByteLength = badCrosswalkBytes.Length };
Require(!CSharpHlsSameRunTargetInputsV1Reader.TryReadV3(badManifestBytes, v7.Project, v7.Assets, v7.Csc,
    badCrosswalkBytes, runtimeBundle, loadObservation, runtimeJoin, v2Images, runtimeImages, badPins,
    out _, out _), "v3 reader accepted a tampered crosswalk count");

Console.WriteLine("PASS same-run target input v1/v2 readers: v1 positive, reverse-order and refusal fixtures; v2 binds v7 runtime bundle, rejects v1 path and missing images; both remain DiagnosticOnly/NotAdmitted");

static byte[] MakeRuntimeJoin(string observationSha, int processId) => JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.8080-csc-runtime-load-join/v1", qualification = "DiagnosticOnly",
    status = "CapturedAnalyzerImagesObservedInPinnedCscChild", limitation = "Diagnostic load observation only",
    buildRequestSha256 = new string('1', 64), cscCommandSha256 = new string('2', 64), cscToolSha256 = new string('3', 64),
    cscChildPid = processId, responseSha256 = new string('4', 64), observationSha256 = observationSha,
    observationArtifact = "csc-managed-assembly-load-observation.json", cscAnalyzerInputCount = 1,
    cscAnalyzerInputSha256s = new[] { new string('5', 64) }, observedAnalyzerInputCount = 1,
    observedAnalyzerInputSha256s = new[] { new string('5', 64) }, generatorCallbacks = "NotEstablished",
    generatedOutputManifestSha256 = new string('6', 64), generatedOutputFiles = 0, generatedOutputBytes = 0,
    generatedOutputCaptureStatus = "DiagnosticOnly/NotAdmitted", generatedOutputCaptureReceipt = (object?)null,
    generatedOutputCaptureAttemptReceipt = (object?)null, generatedOutputEvidenceRefusal = (object?)null,
    generatorCallbackObservation = "NotEstablished", acceptedZeroOutput = "NotEstablished"
});

static bool Read(Case c, out CSharpHlsSameRunTargetInputsResultV1? result, out string error) =>
    CSharpHlsSameRunTargetInputsV1Reader.TryRead(c.Manifest, c.Project, c.Assets, c.Csc, c.Target,
        c.Images, c.Pins, out result, out error);

static void ExpectRefusal(string label, Case c)
{
    if (Read(c, out _, out _)) throw new InvalidOperationException("Expected refusal: " + label);
}

static void VerifyHardwareBridgeReceipt(string receiptPath, string captureRoot)
{
    byte[] targetBytes = File.ReadAllBytes(Path.GetFullPath(receiptPath));
    using JsonDocument targetDoc = JsonDocument.Parse(targetBytes);
    JsonElement target = targetDoc.RootElement;
    string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(captureRoot));
    Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
    foreach (string capturedPath in EnumerateCapturedPaths(target))
    {
        string normalized = capturedPath.Replace('/', Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(Path.Combine(root, normalized));
        string relative = Path.GetRelativePath(root, full);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("HB sidecar capturedPath escapes the fixture capture root.");
        if (!images.ContainsKey(capturedPath)) images.Add(capturedPath, File.ReadAllBytes(full));
    }

    byte[] project = images[target.GetProperty("project").GetProperty("capturedPath").GetString()!].ToArray();
    byte[] assets = images[target.GetProperty("projectAssets").GetProperty("capturedPath").GetString()!].ToArray();
    string projectSha = target.GetProperty("project").GetProperty("sha256").GetString()!;
    byte[] projectCapture = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-sdk-project-capture/v7", ["status"] = "CapturedSdkEvaluatedCompileItems",
        ["projectSha256"] = projectSha, ["targetFramework"] = target.GetProperty("targetFramework").GetString(),
        ["configuration"] = target.GetProperty("configuration").GetString(), ["sdkVersion"] = target.GetProperty("sdkVersion").GetString()
    });
    byte[] csc = "{}"u8.ToArray();
    string runId = target.GetProperty("runId").GetString()!;
    JsonObject manifest = new()
    {
        ["schema"] = "circuitweave.8080-captured-run/v6", ["runId"] = runId,
        ["project"] = new JsonObject { ["sha256"] = projectSha },
        ["sdkProjectCapture"] = Artifact("sdk-project-capture.json", projectCapture),
        ["projectAssets"] = Artifact("project.assets.json", assets),
        ["cscTargetInputCapture"] = Artifact("csc-target-input-capture.json", targetBytes),
        ["cscLaunchResponse"] = new JsonObject { ["sha256"] = target.GetProperty("cscInvocation").GetProperty("responseSha256").GetString() },
        ["cscManagedAssemblyLoadObservation"] = new JsonObject { ["processId"] = target.GetProperty("cscInvocation").GetProperty("pid").GetInt32() }
    };
    byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
    var pins = new CSharpHlsSameRunTargetInputsPinsV1(runId, Sha(manifestBytes), manifestBytes.Length,
        Sha(projectCapture), projectCapture.Length, Sha(assets), assets.Length, Sha(csc), csc.Length, Sha(targetBytes), targetBytes.Length);
    if (Read(new(manifestBytes, projectCapture, assets, csc, targetBytes, images, pins), out _, out string error))
        throw new InvalidOperationException("Core accepted the HB receipt without a final-manifest Csc artifact pin.");
    if (!error.Contains("cscInputs", StringComparison.Ordinal))
        throw new InvalidOperationException("HB receipt was not refused for its absent final-manifest Csc artifact pin: " + error);
    foreach (JsonElement imageRow in EnumerateImageRows(target))
    {
        string capture = imageRow.GetProperty("capturedPath").GetString()!;
        byte[] bytes = images[capture].ToArray();
        if (bytes.LongLength != imageRow.GetProperty("byteLength").GetInt64() || Sha(bytes) != imageRow.GetProperty("sha256").GetString())
            throw new InvalidDataException("HB captured image length/SHA failed: " + capture);
    }
    Console.WriteLine("PASS HB receipt captured images rehashed; Core refuses absent finalized-manifest Csc artifact pin: " + error);
}

static IEnumerable<JsonElement> EnumerateImageRows(JsonElement target)
{
    yield return target.GetProperty("project");
    yield return target.GetProperty("projectAssets");
    yield return target.GetProperty("producerIdentity");
    foreach (JsonElement targetRow in target.GetProperty("targets").EnumerateArray())
        foreach (JsonElement item in targetRow.GetProperty("items").EnumerateArray()) yield return item;
    foreach (JsonElement root in target.GetProperty("cscInvocation").GetProperty("analyzerRoots").EnumerateArray()) yield return root;
}

static IEnumerable<string> EnumerateCapturedPaths(JsonElement target)
{
    yield return target.GetProperty("project").GetProperty("capturedPath").GetString()!;
    yield return target.GetProperty("projectAssets").GetProperty("capturedPath").GetString()!;
    yield return target.GetProperty("producerIdentity").GetProperty("capturedPath").GetString()!;
    foreach (JsonElement targetRow in target.GetProperty("targets").EnumerateArray())
        foreach (JsonElement item in targetRow.GetProperty("items").EnumerateArray())
            yield return item.GetProperty("capturedPath").GetString()!;
    foreach (JsonElement root in target.GetProperty("cscInvocation").GetProperty("analyzerRoots").EnumerateArray())
        yield return root.GetProperty("capturedPath").GetString()!;
}

static Case Make(Action<JsonObject>? mutateObservation = null, string manifestSchema = "circuitweave.8080-captured-run/v6",
    bool mutateCapturedAnalyzer = false, bool mutateManifestTargetPin = false, bool omitManifestCscPin = false,
    bool mutateManifestCscPin = false, bool mutateCscAnalyzer = false)
{
    byte[] projectBytes = [1];
    byte[] assetsBytes = "{}"u8.ToArray();
    byte[] producerBytes = [1, 2, 3];
    byte[] analyzerBytes = [1, 2, 3, 4];
    byte[] dependencyBytes = [1, 2, 3, 4, 5];
    byte[] cscBytes = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
    {
        ["schema"] = "circuitweave.8080-csc-input-capture/v1",
        ["projectSha256"] = Sha(projectBytes), ["targetFramework"] = "net11.0", ["configuration"] = "Release",
        ["analyzers"] = new JsonArray(new JsonObject { ["Path"] = "analyzer/Fixture.Generator.dll", ["bytes"] = analyzerBytes.Length, ["Sha256"] = Sha(analyzerBytes) })
    });
    JsonObject observation = new()
    {
        ["schema"] = CSharpHlsSameRunTargetInputsV1Reader.Schema,
        ["qualification"] = "DiagnosticOnly", ["admission"] = "NotAdmitted", ["runId"] = "fixture-run",
        ["nodeKey"] = "fixture-node", ["captureBoundary"] = "same-build-invocation",
        ["project"] = CapturedFile("C:\\fixture\\Project.csproj", "inputs/Project.csproj", projectBytes),
        ["projectAssets"] = CapturedFile("C:\\fixture\\obj\\project.assets.json", "inputs/project.assets.json", assetsBytes),
        ["targetFramework"] = "net11.0", ["configuration"] = "Release", ["sdkVersion"] = "11.0.100",
        ["producerIdentity"] = new JsonObject { ["id"] = "hardwarebridge.csc-launch-probe/v1", ["path"] = "C:\\fixture\\CscLaunchProbe.exe",
            ["capturedPath"] = "tool/CscLaunchProbe.exe", ["byteLength"] = producerBytes.Length, ["sha256"] = Sha(producerBytes) },
        ["targets"] = new JsonArray
        {
            new JsonObject { ["name"] = "ResolveTargetingPackAssets", ["startSequence"] = 1, ["completionSequence"] = 2, ["result"] = "Success", ["exitCode"] = 0, ["outputsComplete"] = true, ["items"] = new JsonArray() },
            new JsonObject { ["name"] = "ResolveLockFileAnalyzers", ["startSequence"] = 3, ["completionSequence"] = 4, ["result"] = "Success", ["exitCode"] = 0, ["outputsComplete"] = true,
                ["items"] = new JsonArray(
                    TargetItem("Analyzer", "Fixture.Generator.dll", "C:\\fixture\\Fixture.Generator.dll", "analyzers/Fixture.Generator.dll", analyzerBytes),
                    TargetItem("AnalyzerDependency", "Fixture.Dependency.dll", "C:\\fixture\\Fixture.Dependency.dll", "dependencies/Fixture.Dependency.dll", dependencyBytes)) }
        },
        ["cscInvocation"] = new JsonObject { ["nodeKey"] = "fixture-node", ["startSequence"] = 5, ["pid"] = 4242,
            ["childExitCode"] = 0, ["responseSha256"] = Sha("response"u8), ["analyzerRootCount"] = 1,
            ["analyzerRoots"] = new JsonArray(new JsonObject { ["fullPath"] = "C:\\fixture\\Fixture.Generator.dll", ["capturedPath"] = "csc/analyzer/Fixture.Generator.dll",
                ["byteLength"] = analyzerBytes.Length, ["sha256"] = Sha(analyzerBytes) }) }
    };
    mutateObservation?.Invoke(observation);
    if (mutateCapturedAnalyzer) analyzerBytes[0] ^= 0xff;

    byte[] projectCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(new JsonObject
    {
        ["schemaVersion"] = "circuitweave.csharp-hls-sdk-project-capture/v7", ["status"] = "CapturedSdkEvaluatedCompileItems",
        ["projectSha256"] = Sha(projectBytes), ["targetFramework"] = "net11.0", ["configuration"] = "Release", ["sdkVersion"] = "11.0.100"
    });
    byte[] targetBytes = JsonSerializer.SerializeToUtf8Bytes(observation);
    string responseSha = Sha("response"u8);
    JsonObject manifest = new()
    {
        ["schema"] = manifestSchema, ["runId"] = "fixture-run", ["project"] = new JsonObject { ["sha256"] = Sha(projectBytes) },
        ["sdkProjectCapture"] = Artifact("sdk-project-capture.json", projectCaptureBytes),
        ["projectAssets"] = Artifact("project.assets.json", assetsBytes), ["cscInputs"] = Artifact("csc-inputs/csc-input-capture.json", cscBytes),
        ["cscTargetInputCapture"] = Artifact("csc-target-input-capture.json", targetBytes),
        ["cscLaunchResponse"] = new JsonObject { ["sha256"] = responseSha },
        ["cscManagedAssemblyLoadObservation"] = new JsonObject { ["processId"] = 4242 }
    };
    if (mutateManifestTargetPin) manifest["cscTargetInputCapture"]!["sha256"] = Sha("wrong"u8);

    Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal)
    {
        ["inputs/Project.csproj"] = projectBytes,
        ["inputs/project.assets.json"] = assetsBytes,
        ["tool/CscLaunchProbe.exe"] = producerBytes,
        ["analyzers/Fixture.Generator.dll"] = analyzerBytes,
        ["dependencies/Fixture.Dependency.dll"] = dependencyBytes,
        ["csc/analyzer/Fixture.Generator.dll"] = new byte[] { 1, 2, 3, 4 }
    };
    if (mutateCscAnalyzer) images["csc/analyzer/Fixture.Generator.dll"] = new byte[] { 1, 2, 3, 5 };
    if (omitManifestCscPin) manifest.Remove("cscInputs");
    if (mutateManifestCscPin) manifest["cscInputs"]!["sha256"] = Sha("wrong"u8);
    byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
    string targetSha = Sha(targetBytes);
    if (mutateManifestTargetPin) targetSha = Sha("wrong"u8);
    var pins = new CSharpHlsSameRunTargetInputsPinsV1("fixture-run", Sha(manifestBytes), manifestBytes.Length,
        Sha(projectCaptureBytes), projectCaptureBytes.Length, Sha(assetsBytes), assetsBytes.Length, Sha(cscBytes), cscBytes.Length, targetSha, targetBytes.Length);
    return new(manifestBytes, projectCaptureBytes, assetsBytes, cscBytes, targetBytes, images, pins);
}

static JsonObject CapturedFile(string path, string capture, byte[] bytes) => new() { ["path"] = path, ["capturedPath"] = capture, ["byteLength"] = bytes.Length, ["sha256"] = Sha(bytes) };
static JsonObject TargetItem(string kind, string identity, string path, string capture, byte[] bytes) => new()
{ ["itemKind"] = kind, ["itemIdentity"] = identity, ["fullPath"] = path, ["capturedPath"] = capture, ["byteLength"] = bytes.Length, ["sha256"] = Sha(bytes) };
static JsonObject Artifact(string path, byte[] bytes) => new() { ["path"] = path, ["bytes"] = bytes.Length, ["sha256"] = Sha(bytes) };
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
sealed record Case(byte[] Manifest, byte[] Project, byte[] Assets, byte[] Csc, byte[] Target, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Images, CSharpHlsSameRunTargetInputsPinsV1 Pins);
