using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsTargetResolvedAnalyzerInventoryV1Command
{
    private const int MaxAnalyzers = 256;
    private const long MaxAnalyzerBytes = 64L * 1024 * 1024;
    private const long MaxManifestBytes = 2L * 1024 * 1024;
    private const long MaxAssetsBytes = 128L * 1024 * 1024;
    private const long MaxCaptureBytes = 32L * 1024 * 1024;
    private const long MaxCaptureRequestBytes = 1L * 1024 * 1024;
    private const long MaxProjectBytes = 4L * 1024 * 1024;
    private const long MaxSourceBytes = 2L * 1024 * 1024;
    private const long MaxCapturedSourceAggregateBytes = 16L * 1024 * 1024;
    private static readonly string[] Targets = ["ResolveTargetingPackAssets", "ResolveLockFileAnalyzers"];

    internal static bool SupportsRunManifestSchema(string? command, string? schema) =>
        command == "resolve-target-analyzers" && schema == "circuitweave.8080-captured-run/v5" ||
        command == "resolve-target-analyzers-v2" && schema == "circuitweave.8080-captured-run/v6" ||
        command == "resolve-target-analyzers-v3" && schema == "circuitweave.8080-captured-run/v7";

    public static int Run(string[] args) => RunForManifestSchema(args, "circuitweave.8080-captured-run/v5");

    public static int RunV2(string[] args) => RunFromSameRunCapture(args, "circuitweave.8080-captured-run/v6");

    public static int RunV3(string[] args) => RunFromSameRunCapture(args, "circuitweave.8080-captured-run/v7");

    private static int RunFromSameRunCapture(string[] args, string expectedManifestSchema)
    {
        string commandName = expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal)
            ? "resolve-target-analyzers-v3" : "resolve-target-analyzers-v2";
        try
        {
            if (args.Length != 8)
            {
                string manifestLabel = expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal) ? "v7" : "v6";
                throw new ArgumentException($"Usage: csharp-hls {commandName} --run-manifest <{manifestLabel}-manifest.json> --run-manifest-sha256 <external-sha256> --output <new-inventory.json>");
            }
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated " + commandName + " option.");
            if (options.Count != 3) throw new ArgumentException("Missing " + commandName + " option.");

            string manifestPath = ExistingAbsoluteFile(options["--run-manifest"], "run manifest");
            byte[] manifestBytes = ReadBoundedFile(manifestPath, MaxManifestBytes);
            string manifestSha = RequireSha(options["--run-manifest-sha256"], "run manifest SHA-256");
            if (Sha(manifestBytes) != manifestSha) throw new InvalidDataException("Run manifest does not match the external pin.");
            using JsonDocument manifestDocument = JsonDocument.Parse(manifestBytes,
                new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(manifestDocument.RootElement)) throw new InvalidDataException("Run manifest contains a duplicate property.");
            JsonElement manifest = manifestDocument.RootElement;
            if (!SupportsRunManifestSchema(commandName, RequiredString(manifest, "schema")) ||
                RequiredString(manifest, "schema") != expectedManifestSchema)
                throw new InvalidDataException(expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal)
                    ? "V3 target inventory requires captured-run manifest v7."
                    : "V2 target inventory requires captured-run manifest v6.");

            JsonElement projectReference = manifest.GetProperty("sdkProjectCapture");
            JsonElement assetsReference = manifest.GetProperty("projectAssets");
            JsonElement cscReference = manifest.GetProperty("cscInputs");
            JsonElement targetReference = manifest.GetProperty("cscTargetInputCapture");
            string projectPath = ResolveManifestChild(manifestPath, projectReference);
            string assetsPath = ResolveManifestChild(manifestPath, assetsReference);
            string cscPath = ResolveManifestChild(manifestPath, cscReference);
            string targetPath = ResolveManifestChild(manifestPath, targetReference);
            byte[] projectBytes = ReadBoundedFile(projectPath, MaxCaptureBytes);
            byte[] assetsBytes = ReadBoundedFile(assetsPath, MaxAssetsBytes);
            byte[] cscBytes = ReadBoundedFile(cscPath, MaxCaptureBytes);
            byte[] targetBytes = ReadBoundedFile(targetPath, CSharpHlsSameRunTargetInputsV1Reader.MaximumArtifactBytes);
            string runId = RequiredString(manifest, "runId");
            string projectSha = RequiredString(projectReference, "sha256");
            string assetsSha = RequiredString(assetsReference, "sha256");
            string cscSha = RequiredString(cscReference, "sha256");
            string targetSha = RequiredString(targetReference, "sha256");
            IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images = ReadSameRunImages(targetBytes, manifestPath);
            CSharpHlsSameRunTargetInputsPinsV1 pins = new CSharpHlsSameRunTargetInputsPinsV1(runId, manifestSha, manifestBytes.Length,
                projectSha, projectBytes.Length, assetsSha, assetsBytes.Length, cscSha, cscBytes.Length,
                targetSha, targetBytes.Length);
            CSharpHlsSameRunTargetInputsResultV1? sameRun;
            string error;
            string? targetInputSchema = null;
            if (expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal))
            {
                JsonElement bundleReference = manifest.GetProperty("cscRuntimeImageBundle");
                JsonElement loadReference = manifest.GetProperty("cscManagedAssemblyLoadObservation");
                JsonElement joinReference = manifest.GetProperty("cscRuntimeLoadJoin");
                string bundlePath = ResolveManifestChild(manifestPath, bundleReference);
                string loadPath = ResolveManifestChild(manifestPath, loadReference);
                string joinPath = ResolveManifestChild(manifestPath, joinReference);
                byte[] bundleBytes = ReadBoundedFile(bundlePath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumManifestBytes);
                byte[] loadBytes = ReadBoundedFile(loadPath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumObservationBytes);
                byte[] joinBytes = ReadBoundedFile(joinPath, 2 * 1024 * 1024);
                VerifyManifestArtifact(bundleBytes, bundleReference, "runtime image bundle manifest");
                VerifyManifestArtifact(loadBytes, loadReference, "managed-load observation");
                VerifyManifestArtifact(joinBytes, joinReference, "runtime-load join");
                IReadOnlyDictionary<string, ReadOnlyMemory<byte>> runtimeImages = ReadRuntimeImageBundle(bundleBytes, bundlePath);
                targetInputSchema = ReadTargetInputSchema(targetBytes);
                bool accepted = targetInputSchema switch
                {
                    CSharpHlsSameRunTargetInputsV1Reader.Schema =>
                        CSharpHlsSameRunTargetInputsV1Reader.TryReadV2(runManifestBytes: manifestBytes,
                            projectCaptureBytes: projectBytes, projectAssetsBytes: assetsBytes, cscInputCaptureBytes: cscBytes,
                            targetInputCaptureBytes: targetBytes, runtimeBundleManifestBytes: bundleBytes,
                            loadObservationBytes: loadBytes, runtimeJoinBytes: joinBytes, capturedImages: images,
                            runtimeImages: runtimeImages, pins: pins, result: out sameRun, error: out error),
                    "circuitweave.csharp-hls-csc-target-input-capture/v2" =>
                        CSharpHlsSameRunTargetInputsV1Reader.TryReadV3(runManifestBytes: manifestBytes,
                            projectCaptureBytes: projectBytes, projectAssetsBytes: assetsBytes, cscInputCaptureBytes: cscBytes,
                            targetInputCaptureBytes: targetBytes, runtimeBundleManifestBytes: bundleBytes,
                            loadObservationBytes: loadBytes, runtimeJoinBytes: joinBytes, capturedImages: images,
                            runtimeImages: runtimeImages, pins: pins, result: out sameRun, error: out error),
                    _ => throw new InvalidDataException("Same-run v7 target sidecar has an unsupported schema.")
                };
                if (!accepted || sameRun is null)
                    throw new InvalidDataException("Same-run v7 target/Csc/runtime image capture refused: " + error);
            }
            else if (!CSharpHlsSameRunTargetInputsV1Reader.TryRead(manifestBytes, projectBytes, assetsBytes,
                    cscBytes, targetBytes, images, pins, out sameRun, out error) || sameRun is null)
                throw new InvalidDataException("Same-run v6 target/Csc capture refused: " + error);
            if (sameRun.Qualification != "DiagnosticOnly" || sameRun.Admission != "NotAdmitted" ||
                sameRun.CscAnalyzerRootCount == 0 || sameRun.CscRootsMatchedByBytes != sameRun.CscAnalyzerRootCount ||
                !sameRun.TargetsCompletedBeforeCsc)
                throw new InvalidDataException("Same-run target/Csc capture lacks exact diagnostic root coverage.");

            using JsonDocument captureDocument = JsonDocument.Parse(targetBytes,
                new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            List<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> analyzerPins = [];
            List<object> analyzerRows = [];
            StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            HashSet<string> seenPaths = new(pathComparer);
            int ordinal = 0;
            foreach (JsonElement target in captureDocument.RootElement.GetProperty("targets").EnumerateArray())
            {
                if (targetInputSchema == "circuitweave.csharp-hls-csc-target-input-capture/v2" &&
                    RequiredString(target, "name") != "BeforeCoreCompile") continue;
            foreach (JsonElement item in target.GetProperty("items").EnumerateArray())
            {
                if (RequiredString(item, "itemKind") != "Analyzer") continue;
                string path = RequiredString(item, "fullPath");
                long length = item.GetProperty("byteLength").GetInt64();
                string sha = RequireSha(RequiredString(item, "sha256"), "captured analyzer SHA-256");
                if (!seenPaths.Add(path)) continue;
                    CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin pin = new CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin(path, length, sha);
                analyzerPins.Add(pin);
                analyzerRows.Add(new { ordinal = ordinal++, fullPath = path, byteLength = length, sha256 = sha });
            }
            }
            if (analyzerPins.Count is < 1 or > MaxAnalyzers)
                throw new InvalidDataException("Same-run target capture analyzer set is empty or over bound.");

            JsonElement targetCapture = captureDocument.RootElement;
            string sdkVersion = RequiredString(targetCapture, "sdkVersion");
            string targetFramework = RequiredString(targetCapture, "targetFramework");
            string configuration = RequiredString(targetCapture, "configuration");
            object document = new
            {
                schema = CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader.Schema,
                qualification = "DiagnosticOnly", admission = "NotAdmitted", runId,
                runManifestSha256 = manifestSha, projectCaptureSha256 = projectSha,
                projectAssetsSha256 = assetsSha, sdkVersion, targetFramework, configuration,
                targets = Targets, restoreRequested = false, coreCompileRequested = false,
                cscRequested = false, projectAssetsUnchanged = true, analyzers = analyzerRows
            };
            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(document,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            if (outputBytes.Length > 256 * 1024)
                throw new InvalidDataException("Same-run target inventory exceeds 256 KiB.");
            CSharpHlsTargetResolvedAnalyzerInventoryV1Pins expectedPins = new CSharpHlsTargetResolvedAnalyzerInventoryV1Pins(runId, manifestSha,
                projectSha, assetsSha, sdkVersion, targetFramework, configuration);
            if (!CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader.TryRead(outputBytes, Sha(outputBytes),
                    expectedPins, analyzerPins, out _, out string readerError))
                throw new InvalidDataException("Same-run target inventory failed its diagnostic reader: " + readerError);

            string outputPath = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) || !Directory.Exists(Path.GetDirectoryName(outputPath)) || File.Exists(outputPath))
                throw new InvalidDataException("Inventory output must be a new absolute file in an existing directory.");
            EnsureNoReparseFile(Path.GetDirectoryName(outputPath)!);
            string temporary = outputPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(outputBytes);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, outputPath, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "DiagnosticOnly", admission = "NotAdmitted", runId,
                analyzerCount = analyzerPins.Count, cscAnalyzerRootCount = sameRun.CscAnalyzerRootCount,
                cscRootsMatchedByBytes = sameRun.CscRootsMatchedByBytes,
                targetsCompletedBeforeCsc = sameRun.TargetsCompletedBeforeCsc,
                output = outputPath, outputSha256 = Sha(outputBytes),
                finalAnalyzerItemCount = sameRun.FinalAnalyzerItemCount,
                cscRootsMatchedFinalAnalyzerItems = sameRun.CscRootsMatchedFinalAnalyzerItems,
                finalAnalyzerItemCoverage = sameRun.FinalAnalyzerItemCoverage
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message }));
            return 2;
        }
    }

    private static int RunForManifestSchema(string[] args, string expectedManifestSchema)
    {
        if (args.Length is not (16 or 18))
        {
            string command = expectedManifestSchema.EndsWith("/v6", StringComparison.Ordinal)
                ? "resolve-target-analyzers-v2" : "resolve-target-analyzers";
            Console.Error.WriteLine($"Usage: csharp-hls {command} --project <csproj> --project-capture <capture-v7.json> --project-assets <project.assets.json> --run-manifest <run-manifest.json> --run-manifest-sha256 <external-sha256> --package-root <restored-package-root> --output <new-inventory.json> [--dotnet-root <pinned-sdk-root>]");
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int index = 2; index < args.Length; index += 2)
                if (args[index] is not ("--project" or "--project-capture" or "--project-assets" or
                        "--run-manifest" or "--run-manifest-sha256" or "--package-root" or "--output" or "--dotnet-root") ||
                    !options.TryAdd(args[index], args[index + 1]))
                    throw new ArgumentException("Unknown or duplicated resolve-target-analyzers option.");
            foreach (string required in new[] { "--project", "--project-capture", "--project-assets", "--run-manifest",
                         "--run-manifest-sha256", "--package-root", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");

            string projectPath = ExistingAbsoluteFile(options["--project"], "project");
            string capturePath = ExistingAbsoluteFile(options["--project-capture"], "project capture");
            string assetsPath = ExistingAbsoluteFile(options["--project-assets"], "project assets");
            string manifestPath = ExistingAbsoluteFile(options["--run-manifest"], "run manifest");
            string packageRoot = ExistingAbsoluteDirectory(options["--package-root"], "package root");
            string manifestSha = RequireSha(options["--run-manifest-sha256"], "run manifest SHA-256");
            string projectShaBefore = ShaFile(projectPath, MaxProjectBytes);
            string captureShaBefore = ShaFile(capturePath, MaxCaptureBytes);
            string assetsShaBefore = ShaFile(assetsPath, MaxAssetsBytes);
            string manifestShaActual = ShaFile(manifestPath, MaxManifestBytes);
            if (manifestShaActual != manifestSha)
                throw new InvalidDataException("Run manifest does not match the external SHA-256 pin.");

            using JsonDocument manifestDocument = JsonDocument.Parse(ReadBoundedFile(manifestPath, MaxManifestBytes),
                new JsonDocumentOptions { MaxDepth = 24, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(manifestDocument.RootElement))
                throw new InvalidDataException("Run manifest contains a duplicate JSON property.");
            JsonElement manifest = manifestDocument.RootElement;
            if (RequiredString(manifest, "schema") != expectedManifestSchema)
                throw new InvalidDataException("Run manifest schema does not match this reader version.");
            string runId = RequiredString(manifest, "runId");
            string expectedProjectSha = RequiredString(manifest.GetProperty("project"), "sha256");
            string expectedCaptureSha = RequiredString(manifest.GetProperty("sdkProjectCapture"), "sha256");
            string expectedAssetsSha = RequiredString(manifest.GetProperty("projectAssets"), "sha256");
            if (projectShaBefore != expectedProjectSha || captureShaBefore != expectedCaptureSha || assetsShaBefore != expectedAssetsSha)
                throw new InvalidDataException("Project, capture or project.assets bytes do not match the run manifest pins.");

            using (JsonDocument assetsDocument = JsonDocument.Parse(ReadBoundedFile(assetsPath, MaxAssetsBytes),
                       new JsonDocumentOptions { MaxDepth = 24, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow }))
            {
                JsonElement folders = assetsDocument.RootElement.GetProperty("packageFolders");
                StringComparison pathComparison = OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                bool packageRootPinned = folders.EnumerateObject().Any(folder =>
                    string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Name)),
                        Path.TrimEndingDirectorySeparator(packageRoot), pathComparison));
                if (!packageRootPinned)
                    throw new InvalidDataException("Package root does not match a packageFolders entry in the frozen project.assets.json.");
            }

            using JsonDocument captureDocument = JsonDocument.Parse(ReadBoundedFile(capturePath, MaxCaptureBytes),
                new JsonDocumentOptions { MaxDepth = 24, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(captureDocument.RootElement) ||
                RequiredString(captureDocument.RootElement, "schemaVersion") != "circuitweave.csharp-hls-sdk-project-capture/v7" ||
                RequiredString(captureDocument.RootElement, "projectSha256") != expectedProjectSha)
                throw new InvalidDataException("Pinned SDK project capture is malformed or is not capture v7.");
            JsonElement capturedSources = captureDocument.RootElement.GetProperty("snapshot").GetProperty("sources");
            int expectedSourceCount = manifest.GetProperty("sdkProjectCapture").GetProperty("sourceCount").GetInt32();
            if (capturedSources.ValueKind != JsonValueKind.Array || capturedSources.GetArrayLength() != expectedSourceCount ||
                expectedSourceCount is < 1 or > 4096)
                throw new InvalidDataException("Capture v7 source rows do not match the run manifest count.");
            string projectRoot = Path.GetDirectoryName(projectPath)!;
            VerifyCapturedSourceRows(projectRoot, capturedSources);

            JsonElement captureRequestReference = manifest.GetProperty("sdkProjectCaptureRequest");
            string captureRequestPath = ResolveManifestChild(manifestPath, captureRequestReference);
            string captureRequestSha = RequiredString(captureRequestReference, "sha256");
            if (ShaFile(captureRequestPath, MaxCaptureRequestBytes) != captureRequestSha)
                throw new InvalidDataException("SDK capture request bytes do not match the run manifest.");
            using JsonDocument captureRequestDocument = JsonDocument.Parse(ReadBoundedFile(captureRequestPath, MaxCaptureRequestBytes),
                new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            if (HasDuplicateProperties(captureRequestDocument.RootElement))
                throw new InvalidDataException("SDK capture request contains a duplicate JSON property.");
            JsonElement captureRequest = captureRequestDocument.RootElement;
            string targetFramework = RequiredString(captureRequest, "targetFramework");
            string configuration = RequiredString(captureRequest, "configuration");
            if (RequiredString(captureDocument.RootElement, "targetFramework") != targetFramework ||
                RequiredString(captureDocument.RootElement, "configuration") != configuration ||
                RequiredString(captureDocument.RootElement, "sdkVersion") != CSharpHlsRequestReaderV2.BuildSdkVersion)
                throw new InvalidDataException("Capture v7 TFM, configuration or SDK version does not match the run manifest.");
            if (RequiredString(captureRequest, "projectSha256") != expectedProjectSha ||
                RequiredString(captureRequest, "restoreAssetsSha256") != expectedAssetsSha)
                throw new InvalidDataException("Run manifest SDK capture request does not join to the pinned project/assets.");

            string sdkVersion = CSharpHlsRequestReaderV2.BuildSdkVersion;
            CSharpHlsMsBuildEvaluationV1 evaluation = CSharpHlsMsBuildEvaluatorV1.Evaluate(
                projectPath, targetFramework, configuration, sdkVersion,
                expectedCompileFiles: null, expectedAnalyzerFiles: null, expectedAdditionalFiles: null,
                expectedAnalyzerConfigFiles: null, expectedEmbeddedFiles: null,
                expectedProperties: new Dictionary<string, string>(StringComparer.Ordinal),
                pinnedDotnetRoot: options.GetValueOrDefault("--dotnet-root"),
                nuGetPackageRootForReferenceQuery: packageRoot,
                projectExtensionsPathForEvaluation: Path.GetDirectoryName(assetsPath),
                queryTargetResolvedAnalyzers: true);
            if (evaluation.TargetResolvedAnalyzerFiles.Count is < 1 or > MaxAnalyzers)
                throw new InvalidDataException("Target-resolved analyzer count is outside bounds.");

            List<object> analyzers = [];
            long totalBytes = 0;
            List<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> analyzerPins = [];
            foreach (string analyzerPath in evaluation.TargetResolvedAnalyzerFiles)
            {
                EnsureNoReparseFile(analyzerPath);
                FileInfo info = new(analyzerPath);
                if (!info.Exists || info.Length is < 1 or > MaxAnalyzerBytes || info.Length > MaxAnalyzerBytes - totalBytes)
                    throw new InvalidDataException("Target-resolved analyzer file is missing, empty or oversized.");
                byte[] bytes = ReadBoundedFile(analyzerPath, MaxAnalyzerBytes - totalBytes);
                if (bytes.LongLength != info.Length || (totalBytes += bytes.LongLength) > MaxAnalyzerBytes)
                    throw new InvalidDataException("Target-resolved analyzer files changed or exceeded their aggregate byte bound.");
                string sha256 = Sha(bytes);
                analyzerPins.Add(new(analyzerPath, bytes.LongLength, sha256));
                analyzers.Add(new { ordinal = analyzerPins.Count - 1, fullPath = analyzerPath, byteLength = bytes.LongLength, sha256 });
            }

            if (ShaFile(projectPath, MaxProjectBytes) != projectShaBefore || ShaFile(capturePath, MaxCaptureBytes) != captureShaBefore ||
                ShaFile(assetsPath, MaxAssetsBytes) != assetsShaBefore || ShaFile(manifestPath, MaxManifestBytes) != manifestSha)
                throw new InvalidDataException("A pinned project input changed during target resolution.");
            VerifyCapturedSourceRows(projectRoot, capturedSources);

            object document = new
            {
                schema = "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1",
                qualification = "DiagnosticOnly",
                admission = "NotAdmitted",
                runId,
                runManifestSha256 = manifestSha,
                projectCaptureSha256 = captureShaBefore,
                projectAssetsSha256 = assetsShaBefore,
                sdkVersion,
                targetFramework,
                configuration,
                targets = Targets,
                restoreRequested = false,
                coreCompileRequested = false,
                cscRequested = false,
                projectAssetsUnchanged = true,
                analyzers
            };
            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(document,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            if (outputBytes.Length > 256 * 1024)
                throw new InvalidDataException("Target-resolved analyzer inventory exceeds its document bound.");

            CSharpHlsTargetResolvedAnalyzerInventoryV1Pins expectedPins = new(runId, manifestSha,
                captureShaBefore, assetsShaBefore, sdkVersion, targetFramework, configuration);
            if (!CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader.TryRead(outputBytes, Sha(outputBytes),
                    expectedPins, analyzerPins, out _, out string readerError))
                throw new InvalidDataException("Target-resolved analyzer inventory failed its diagnostic reader: " + readerError);

            string outputPath = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) || !Directory.Exists(Path.GetDirectoryName(outputPath)) || File.Exists(outputPath))
                throw new InvalidDataException("Inventory output must be a new absolute file in an existing directory.");
            EnsureNoReparseFile(Path.GetDirectoryName(outputPath)!);
            string temporary = outputPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(outputBytes);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, outputPath, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "DiagnosticOnly",
                admission = "NotAdmitted",
                runId,
                analyzerCount = analyzerPins.Count,
                projectAssetsSha256 = assetsShaBefore,
                output = outputPath,
                outputSha256 = Sha(outputBytes)
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message }));
            return 2;
        }
    }

    private static IReadOnlyDictionary<string, ReadOnlyMemory<byte>> ReadSameRunImages(byte[] targetBytes,
        string manifestPath)
    {
        using JsonDocument document = JsonDocument.Parse(targetBytes,
            new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(document.RootElement)) throw new InvalidDataException("Same-run target capture contains a duplicate property.");
        JsonElement capture = document.RootElement;
        HashSet<string> relativePaths = new(StringComparer.Ordinal);
        Add(capture.GetProperty("project"));
        Add(capture.GetProperty("projectAssets"));
        Add(capture.GetProperty("producerIdentity"));
        foreach (JsonElement target in capture.GetProperty("targets").EnumerateArray())
            foreach (JsonElement item in target.GetProperty("items").EnumerateArray()) Add(item);
        foreach (JsonElement root in capture.GetProperty("cscInvocation").GetProperty("analyzerRoots").EnumerateArray()) Add(root);

        string runRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        string bundleRoot = Path.GetFullPath(Path.Combine(runRoot, "csc-target-input-images"));
        Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
        long total = 0;
        foreach (string relative in relativePaths)
        {
            if (!relative.StartsWith("inputs/", StringComparison.Ordinal))
                throw new InvalidDataException("Same-run image path is outside the expected input bundle.");
            string platformRelative = relative.Replace('/', Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(Path.Combine(bundleRoot, platformRelative));
            string fromRoot = Path.GetRelativePath(bundleRoot, full);
            if (Path.IsPathRooted(fromRoot) || fromRoot == ".." ||
                fromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Same-run image path escaped its bundle.");
            EnsureNoReparseFile(full);
            byte[] bytes = ReadBoundedFile(full, CSharpHlsSameRunTargetInputsV1Reader.MaximumImageBytes);
            total = checked(total + bytes.LongLength);
            if (total > 256L * 1024 * 1024) throw new InvalidDataException("Same-run images exceed the aggregate byte limit.");
            images.Add(relative, bytes);
        }
        return images;

        void Add(JsonElement row)
        {
            string path = RequiredString(row, "capturedPath");
            if (Path.IsPathRooted(path) || path.Split('/').Any(part => part is "" or "." or ".." || part.Any(char.IsControl)) ||
                !relativePaths.Add(path))
                throw new InvalidDataException("Same-run image path is unsafe or duplicated.");
        }
    }

    private static IReadOnlyDictionary<string, ReadOnlyMemory<byte>> ReadRuntimeImageBundle(byte[] bundleBytes,
        string bundleManifestPath)
    {
        using JsonDocument document = JsonDocument.Parse(bundleBytes,
            new JsonDocumentOptions { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (document.RootElement.ValueKind != JsonValueKind.Object || HasDuplicateProperties(document.RootElement))
            throw new InvalidDataException("Runtime image bundle contains a duplicate property.");
        if (!document.RootElement.TryGetProperty("images", out JsonElement rows))
            throw new InvalidDataException("Runtime image bundle has no images inventory.");
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImages)
            throw new InvalidDataException("Runtime image bundle inventory is empty, malformed, or over bound.");

        string bundleRoot = Path.GetDirectoryName(Path.GetFullPath(bundleManifestPath))!;
        Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
        long total = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("byteLength", out JsonElement lengthValue) ||
                !lengthValue.TryGetInt64(out long expectedLength))
                throw new InvalidDataException("Runtime image bundle row has no valid byte length.");
            string relative = RequiredString(row, "relativePath");
            if (!relative.StartsWith("images/", StringComparison.Ordinal) || relative.Contains('\\') ||
                relative.Split('/').Any(part => part is "" or "." or ".." || part.Any(char.IsControl)))
                throw new InvalidDataException("Runtime image bundle path is unsafe or outside its images directory.");
            if (expectedLength is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes)
                throw new InvalidDataException("Runtime image bundle image length is outside its bound.");
            string full = Path.GetFullPath(Path.Combine(bundleRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
            string fromRoot = Path.GetRelativePath(bundleRoot, full);
            if (Path.IsPathRooted(fromRoot) || fromRoot == ".." ||
                fromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Runtime image bundle path escaped its run artifact directory.");
            EnsureNoReparseFile(full);
            byte[] bytes = ReadBoundedFile(full, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes);
            if (bytes.LongLength != expectedLength)
                throw new InvalidDataException("Runtime image bundle image length differs from its manifest row.");
            total = checked(total + bytes.LongLength);
            if (total > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumTotalImageBytes)
                throw new InvalidDataException("Runtime image bundle exceeds the aggregate image byte limit.");
            if (!images.TryAdd(relative, bytes))
                throw new InvalidDataException("Runtime image bundle contains duplicate relative paths.");
        }
        return images;
    }

    private static void VerifyManifestArtifact(byte[] bytes, JsonElement reference, string label)
    {
        if (reference.GetProperty("bytes").GetInt64() != bytes.LongLength ||
            Sha(bytes) != RequireSha(RequiredString(reference, "sha256"), label + " SHA-256"))
            throw new InvalidDataException("Run-manifest pin mismatch for " + label + ".");
    }

    private static string ExistingAbsoluteFile(string path, string name)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException(name + " path must be absolute.");
        string full = Path.GetFullPath(path);
        EnsureNoReparseFile(full);
        if (!File.Exists(full)) throw new InvalidDataException(name + " file is missing.");
        return full;
    }

    private static string ExistingAbsoluteDirectory(string path, string name)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException(name + " path must be absolute.");
        string full = Path.GetFullPath(path);
        EnsureNoReparseFile(full);
        if (!Directory.Exists(full)) throw new InvalidDataException(name + " directory is missing.");
        return full;
    }

    private static string RequiredString(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! :
        throw new InvalidDataException("Run manifest is missing string property " + name + ".");

    private static string ResolveManifestChild(string manifestPath, JsonElement reference)
    {
        string relative = RequiredString(reference, "path");
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\']).Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Run manifest child path is unsafe.");
        string directory = Path.GetDirectoryName(manifestPath)!;
        string resolved = Path.GetFullPath(Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar)));
        string relativeResolved = Path.GetRelativePath(directory, resolved);
        if (Path.IsPathRooted(relativeResolved) || relativeResolved == ".." ||
            relativeResolved.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Run manifest child path escapes the run directory.");
        return ExistingAbsoluteFile(resolved, "run manifest child");
    }

    private static void VerifyCapturedSourceRows(string projectRoot, JsonElement sources)
    {
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        HashSet<string> paths = new(comparer);
        long totalSourceBytes = 0;
        foreach (JsonElement source in sources.EnumerateArray())
        {
            string relative = RequiredString(source, "path").Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relative) || relative.Split(Path.DirectorySeparatorChar).Any(part =>
                    part is "" or "." or ".." || part.Any(char.IsControl)) || !paths.Add(relative))
                throw new InvalidDataException("Capture v7 contains an unsafe or duplicate source path.");
            string fullPath = Path.GetFullPath(Path.Combine(projectRoot, relative));
            string relativeFullPath = Path.GetRelativePath(projectRoot, fullPath);
            if (Path.IsPathRooted(relativeFullPath) || relativeFullPath == ".." ||
                relativeFullPath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Capture v7 source path escapes the pinned project copy.");
            EnsureNoReparsePath(fullPath, projectRoot);
            string encodedSource = RequiredString(source, "base64");
            if (encodedSource.Length is < 4 or > 2_796_204 || encodedSource.Length % 4 != 0)
                throw new InvalidDataException("Capture v7 source base64 exceeds its encoded size bound.");
            int padding = encodedSource.EndsWith("==", StringComparison.Ordinal) ? 2 :
                encodedSource.EndsWith("=", StringComparison.Ordinal) ? 1 : 0;
            long decodedLength = (long)(encodedSource.Length / 4) * 3 - padding;
            if (decodedLength is < 1 or > MaxSourceBytes || totalSourceBytes + decodedLength > MaxCapturedSourceAggregateBytes)
                throw new InvalidDataException("Capture v7 source bytes exceed their individual or aggregate bound.");
            byte[] expectedBytes;
            try { expectedBytes = Convert.FromBase64String(encodedSource); }
            catch (FormatException) { throw new InvalidDataException("Capture v7 source bytes are not valid base64."); }
            if (expectedBytes.LongLength != decodedLength ||
                (totalSourceBytes += expectedBytes.LongLength) > MaxCapturedSourceAggregateBytes ||
                Sha(expectedBytes) != RequiredString(source, "sha256"))
                throw new InvalidDataException("Capture v7 source bytes fail their bounded size or SHA-256 pin.");
            FileInfo sourceInfo = new(fullPath);
            if (!sourceInfo.Exists || sourceInfo.Length != expectedBytes.LongLength || sourceInfo.Length > MaxSourceBytes)
                throw new InvalidDataException("Pinned project copy source length differs from the bounded capture: " + relative);
            byte[] actualBytes = ReadBoundedFile(fullPath, MaxSourceBytes);
            if (!actualBytes.AsSpan().SequenceEqual(expectedBytes))
                throw new InvalidDataException("Pinned project copy source bytes do not exactly match capture v7: " + relative);
        }
    }

    private static void EnsureNoReparsePath(string path, string boundary)
    {
        string fullBoundary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(boundary));
        string current = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(fullBoundary, current);
        if (Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Path escapes its pinned root.");
        while (true)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse point encountered within the pinned project copy: " + current);
            if (string.Equals(current, fullBoundary, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            current = Path.GetDirectoryName(current) ??
                throw new InvalidDataException("Cannot walk source path parents to the project root.");
        }
    }

    private static string ReadTargetInputSchema(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(),
            new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || HasDuplicateProperties(root) ||
            !root.TryGetProperty("schema", out JsonElement schema) ||
            schema.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(schema.GetString()))
            throw new InvalidDataException("Same-run target sidecar has no unique schema discriminator.");
        return schema.GetString()!;
    }

    private static string RequireSha(string value, string name) =>
        value.Length == 64 && value.All(char.IsAsciiHexDigit) && value == value.ToLowerInvariant()
            ? value : throw new InvalidDataException(name + " is malformed.");

    private static string ShaFile(string path, long maxBytes) => Sha(ReadBoundedFile(path, maxBytes));

    private static byte[] ReadBoundedFile(string path, long maxBytes)
    {
        FileInfo before = new(path);
        if (!before.Exists || before.Length < 1 || before.Length > maxBytes || before.Length > int.MaxValue)
            throw new InvalidDataException("Input file is missing, empty or exceeds its byte bound: " + path);
        byte[] bytes = new byte[(int)before.Length];
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != bytes.LongLength)
            throw new InvalidDataException("Input file changed before bounded read: " + path);
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || new FileInfo(path).Length != bytes.LongLength)
            throw new InvalidDataException("Input file changed during bounded read: " + path);
        return bytes;
    }
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!names.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                if (HasDuplicateProperties(item)) return true;
        return false;
    }

    private static void EnsureNoReparseFile(string path)
    {
        string current = Path.GetFullPath(path);
        string root = Path.GetPathRoot(current) ?? throw new InvalidDataException("Cannot resolve inventory path root.");
        while (true)
        {
            FileAttributes attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse points are not allowed in inventory inputs or outputs: " + current);
            if (string.Equals(current, root, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
            current = Path.GetDirectoryName(current) ??
                throw new InvalidDataException("Cannot walk inventory input parents to the filesystem root.");
        }
    }
}
