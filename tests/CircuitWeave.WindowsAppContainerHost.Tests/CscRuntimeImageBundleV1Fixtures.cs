using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscRuntimeImageBundleV1Fixtures
{
    private const string RunId = "bundle-fixture-run-v1";
    private const int ProcessId = 8123;
    private const string RelativePath = "images/runtime-0000.dll";

    public static void Run()
    {
        byte[] image = File.ReadAllBytes(typeof(CscRuntimeImageBundleV1Fixtures).Assembly.Location);
        string identity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(image);
        string imageSha = Hash(image);
        byte[] observation = Observation(identity, image.Length, imageSha);
        string observationSha = Hash(observation);
        byte[] manifest = Manifest(identity, image.Length, imageSha, observationSha, RelativePath);
        Dictionary<string, ReadOnlyMemory<byte>> imageMap = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
            { [RelativePath] = image };

        Accept(manifest, observation, imageMap, "valid exact image bundle");
        Refuse(manifest, observation, imageMap, new string('0', 64),
            observationSha, "wrong external bundle pin");
        Refuse(manifest, Observation(identity, image.Length, imageSha, truncated: true), imageMap,
            Hash(manifest), null, "truncated observation");
        Refuse(Manifest(identity, image.Length, imageSha, observationSha, "../escape.dll"), observation,
            imageMap, null, null, "path traversal");
        Refuse(manifest, observation, new Dictionary<string, ReadOnlyMemory<byte>>(), null, null,
            "missing retained image");
        Dictionary<string, ReadOnlyMemory<byte>> extraImage = new Dictionary<string, ReadOnlyMemory<byte>>(imageMap, StringComparer.Ordinal)
            { ["images/extra.dll"] = image };
        Refuse(manifest, observation, extraImage, null, null, "unreferenced retained image");
        byte[] tampered = image.ToArray(); tampered[^1] ^= 0x01;
        Refuse(manifest, observation, new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
            { [RelativePath] = tampered }, null, null, "image byte mutation");
        Refuse(Manifest("Other.Assembly, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null",
                image.Length, imageSha, observationSha, RelativePath), observation, imageMap, null, null,
            "PE identity mismatch");
        Refuse(WithDuplicateField(manifest), observation, imageMap, null, null, "duplicate bundle field");
        Refuse(WithUnknownField(manifest), observation, imageMap, null, null, "unknown bundle field");

        RunCapturedRunV7Checks(identity, image, observation, imageMap);

        Console.WriteLine("PASS Csc runtime image bundle v1: exact inventory, externally pinned load observation, PE identity and byte hashes accepted; truncation, missing/extra/tampered images, path escape, duplicate/unknown fields and identity mismatch refused; DiagnosticOnly/NotAdmitted, dependency closure remains NotEstablished.");
    }

    private static void RunCapturedRunV7Checks(string identity, byte[] image, byte[] observation,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap)
    {
        string observationSha = Hash(observation);
        byte[] bundle = Manifest(identity, image.Length, Hash(image), observationSha, RelativePath);
        byte[] runtimeJoin = RuntimeJoin(observationSha, ProcessId);
        byte[] runManifest = RunManifest(bundle, observation, runtimeJoin);
        AcceptV7(runManifest, bundle, observation, runtimeJoin, imageMap, "valid run-manifest v7");
        RefuseV7(runManifest, bundle, observation, runtimeJoin, imageMap,
            runManifestSha: new string('0', 64), label: "wrong external run-manifest pin");
        RefuseV7(runManifest, bundle, observation, runtimeJoin, imageMap,
            schema: "circuitweave.8080-captured-run/v8", label: "unknown run-manifest version");
        byte[] wrongJoin = RuntimeJoin(observationSha, ProcessId + 1);
        RefuseV7(RunManifest(bundle, observation, wrongJoin), bundle, observation, wrongJoin, imageMap,
            label: "runtime join process mismatch");
        RefuseV7(runManifest, bundle, observation, observation, imageMap,
            label: "runtime join schema mismatch");
        RefuseV7(runManifest, bundle, Observation(identity, image.Length, Hash(image), truncated: true), runtimeJoin,
            imageMap, label: "v7 outer reader refuses truncated observation");
        RunWriterChecks(identity, image, Hash(image));
    }

    private static void RunWriterChecks(string identity, byte[] image, string imageSha)
    {
        _ = imageSha;
        string fixtureRoot = Path.Combine(Path.GetTempPath(), "cw-runtime-image-bundle-fixture-" + Guid.NewGuid().ToString("N"));
        string sandbox = Path.Combine(fixtureRoot, "sandbox");
        Directory.CreateDirectory(sandbox);
        string source = Path.Combine(sandbox, "staged-sdk", "Roslyn", "bincore", "fixture.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllBytes(source, image);
        try
        {
            byte[] observation = WriterObservation(identity, source, image.Length, imageSha);
            string goodRun = Path.Combine(fixtureRoot, "good-run"); Directory.CreateDirectory(goodRun);
            CscRuntimeImageBundleCaptureV1 capture = CscRuntimeImageBundleWriterV1.Capture(sandbox, goodRun, RunId, observation);
            Require(capture.ImageCount == 1 && capture.Images.Count == 1 && File.Exists(capture.ManifestPath),
                "Runtime-image writer did not atomically retain its complete inventory.");
            Require(CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(capture.ManifestBytes, capture.ManifestSha256,
                observation, capture.LoadObservationSha256, RunId, ProcessId, capture.Images, out _, out string error),
                "Runtime-image writer output refused by Core reader: " + error);

            AssertWriterRefuses(fixtureRoot, sandbox, WriterObservation(identity,
                Path.Combine(fixtureRoot, "outside.dll"), image.Length, imageSha), "outside source path");
            AssertWriterRefuses(fixtureRoot, sandbox, WriterObservation(identity, source, image.Length,
                new string('0', 64)), "source byte hash mismatch");
            AssertWriterRefuses(fixtureRoot, sandbox, WriterObservation(identity, source, image.Length, imageSha, truncated: true),
                "truncated source observation");
            Require(!Directory.Exists(Path.Combine(fixtureRoot, "outside source path-run", "csc-runtime-image-bundle")),
                "Refused runtime-image writer left a final bundle.");
        }
        finally
        {
            if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    private static void AssertWriterRefuses(string root, string sandbox, byte[] observation, string label)
    {
        string run = Path.Combine(root, label + "-run"); Directory.CreateDirectory(run);
        try
        {
            _ = CscRuntimeImageBundleWriterV1.Capture(sandbox, run, RunId, observation);
            throw new InvalidOperationException("Runtime-image writer accepted " + label + ".");
        }
        catch (InvalidDataException) { }
        Require(!Directory.Exists(Path.Combine(run, "csc-runtime-image-bundle")),
            "Refused runtime-image writer left a final bundle for " + label + ".");
    }

    private static byte[] WriterObservation(string identity, string path, long bytes, string sha, bool truncated = false) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csc-managed-assembly-load-observation/v3", qualification = "DiagnosticOnly",
            hashScope = "FileBytesHashed", terminal = new { @event = "ProcessExit", environmentExitCodeAtEvent = 0 },
            processId = ProcessId, processPath = "C:/sandbox/sdk/Roslyn/bincore/csc.exe",
            commandLine = "csc.exe /noconfig @response.rsp", assemblyCount = 1, maximumAssemblyCount = 4096,
            truncated, assemblies = new[] { new { identity, location = path, fileByteLength = bytes,
                fileSha256 = sha, fileCaptureStatus = "FileBytesHashed", loadContextName = "Default" } },
            binderEvents = Array.Empty<object>(), binderEventsTruncated = false
        });

    private static void AcceptV7(byte[] runManifest, byte[] bundle, byte[] observation, byte[] runtimeJoin,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string label)
    {
        bool ok = CSharpHlsCapturedRunV7RuntimeImageBundleReader.TryRead(runManifest, Hash(runManifest),
            bundle, observation, runtimeJoin, imageMap, out CSharpHlsCscRuntimeImageBundleV1Result? result, out string error);
        Require(ok, label + " refused: " + error);
        Require(result is { ImageCount: 1, DependencyClosure: "DependencyClosureNotEstablished", Status: "RetainedImagesVerifiedNotAdmitted" },
            label + " upgraded admission or lost the bounded image result.");
    }

    private static void RefuseV7(byte[] runManifest, byte[] bundle, byte[] observation, byte[] runtimeJoin,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string? runManifestSha = null,
        string? schema = null, string? label = null)
    {
        if (schema is not null)
        {
            using JsonDocument doc = JsonDocument.Parse(runManifest);
            Dictionary<string, JsonElement> root = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(doc.RootElement.GetRawText())!;
            root["schema"] = JsonDocument.Parse(JsonSerializer.Serialize(schema)).RootElement.Clone();
            runManifest = JsonSerializer.SerializeToUtf8Bytes(root);
        }
        bool ok = CSharpHlsCapturedRunV7RuntimeImageBundleReader.TryRead(runManifest,
            runManifestSha ?? Hash(runManifest), bundle, observation, runtimeJoin, imageMap, out _, out _);
        Require(!ok, (label ?? "invalid v7 evidence") + " was accepted.");
    }

    private static byte[] RuntimeJoin(string observationSha, int processId) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = CSharpHlsCapturedRunV7RuntimeImageBundleReader.RuntimeJoinSchema,
        qualification = "DiagnosticOnly", status = "CapturedAnalyzerImagesObservedInPinnedCscChild",
        limitation = "Diagnostic load observation only", buildRequestSha256 = new string('1', 64),
        cscCommandSha256 = new string('2', 64), cscToolSha256 = new string('3', 64), cscChildPid = processId,
        responseSha256 = new string('4', 64), observationSha256 = observationSha,
        observationArtifact = "csc-managed-assembly-load-observation.json", cscAnalyzerInputCount = 1,
        cscAnalyzerInputSha256s = new[] { new string('5', 64) }, observedAnalyzerInputCount = 1,
        observedAnalyzerInputSha256s = new[] { new string('5', 64) }, generatorCallbacks = "NotEstablished",
        generatedOutputManifestSha256 = new string('6', 64), generatedOutputFiles = 0, generatedOutputBytes = 0,
        generatedOutputCaptureStatus = "DiagnosticOnly/NotAdmitted", generatedOutputCaptureReceipt = (object?)null,
        generatedOutputCaptureAttemptReceipt = (object?)null, generatedOutputEvidenceRefusal = (object?)null,
        generatorCallbackObservation = "NotEstablished", acceptedZeroOutput = "NotEstablished"
    });

    private static byte[] RunManifest(byte[] bundle, byte[] observation, byte[] runtimeJoin)
    {
        string bundleSha = Hash(bundle), observationSha = Hash(observation), joinSha = Hash(runtimeJoin);
        Dictionary<string, object?> m = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schema"] = CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema,
            ["runId"] = RunId,
            ["cscManagedAssemblyLoadObservation"] = new { path = "csc-managed-assembly-load-observation.json", sha256 = observationSha, bytes = observation.Length, processId = ProcessId },
            ["cscRuntimeLoadJoin"] = new { path = "csc-runtime-load-join.json", sha256 = joinSha, bytes = runtimeJoin.Length, status = "DiagnosticOnly" },
            ["cscRuntimeImageBundle"] = new { path = "csc-runtime-image-bundle/manifest.json", sha256 = bundleSha, bytes = bundle.Length }
        };
        foreach (string field in new[]
        {
            "sourcePinDisposition", "msbuildImportObservation", "restoreRequest", "restoreReceipt", "buildRequest", "projectAssets", "project",
            "sdkProjectCaptureObservation", "sdkProjectCaptureRequest", "sdkProjectCapture", "buildLog", "cscCommand", "cscArgv", "cscInputs",
            "cscAnalyzerCrosswalk", "cscLaunchProbeInputs", "cscLaunchObservation", "cscLoadHookInput", "cscLoadHookAssembly",
            "cscLaunchObservationLog", "cscLaunchResponse", "cscTargetInputCapture", "generatorObservation", "generatedOutputCapture",
            "buildReceipt", "compiledAssembly", "roslynResult", "candidateHandoff"
        }) m[field] = null;
        return JsonSerializer.SerializeToUtf8Bytes(m);
    }

    private static void Accept(byte[] manifest, byte[] observation,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string label)
    {
        bool ok = CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(manifest, Hash(manifest),
            observation, Hash(observation), RunId, ProcessId, imageMap, out CSharpHlsCscRuntimeImageBundleV1Result? result, out string error);
        Require(ok, label + " refused: " + error);
        Require(result is { ImageCount: 1, DependencyClosure: "DependencyClosureNotEstablished", Status: "RetainedImagesVerifiedNotAdmitted" },
            label + " did not remain diagnostic or report the expected exact image count.");
    }

    private static void Refuse(byte[] manifest, byte[] observation,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> imageMap, string? manifestPin,
        string? observationPin, string label)
    {
        bool ok = CSharpHlsCscRuntimeImageBundleV1Reader.TryRead(manifest, manifestPin ?? Hash(manifest),
            observation, observationPin ?? Hash(observation), RunId, ProcessId, imageMap, out _, out _);
        Require(!ok, label + " was accepted.");
    }

    private static byte[] Observation(string identity, long bytes, string sha, bool truncated = false) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csc-managed-assembly-load-observation/v3",
            qualification = "DiagnosticOnly",
            hashScope = "FileBytesHashed",
            terminal = new { @event = "ProcessExit", environmentExitCodeAtEvent = 0 },
            processId = ProcessId,
            processPath = "C:/sdk/Roslyn/bincore/csc.exe",
            commandLine = "csc.exe /noconfig @response.rsp",
            assemblyCount = 1,
            maximumAssemblyCount = 4096,
            truncated,
            assemblies = new[]
            {
                new { identity, location = "C:/sandbox/sdk/Roslyn/bincore/fixture.dll", fileByteLength = bytes,
                    fileSha256 = sha, fileCaptureStatus = "FileBytesHashed", loadContextName = "Default" }
            },
            binderEvents = Array.Empty<object>(),
            binderEventsTruncated = false
        });

    private static byte[] Manifest(string identity, long bytes, string sha, string observationSha, string relativePath) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsCscRuntimeImageBundleV1Reader.Schema,
            qualification = "DiagnosticOnly",
            admission = "NotAdmitted",
            runId = RunId,
            processId = ProcessId,
            loadObservationSha256 = observationSha,
            images = new[]
            {
                new { identity, observedPath = "C:/sandbox/sdk/Roslyn/bincore/fixture.dll",
                    relativePath, byteLength = bytes, sha256 = sha }
            }
        });

    private static byte[] WithDuplicateField(byte[] manifest) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(manifest).Replace("\"processId\":8123", "\"processId\":8123,\"processId\":8123", StringComparison.Ordinal));

    private static byte[] WithUnknownField(byte[] manifest) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(manifest).Replace("\"admission\":\"NotAdmitted\"", "\"admission\":\"NotAdmitted\",\"unexpected\":true", StringComparison.Ordinal));

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
