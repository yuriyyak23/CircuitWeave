using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>Produces a research-only PE metadata role report for the exact analyzer images in one captured Csc input set.</summary>
internal static class CSharpHlsAnalyzerPeRoleClassificationCommand
{
    private const int MaxManifestBytes = 2 * 1024 * 1024;
    private const int MaxInputCaptureBytes = 4 * 1024 * 1024;
    private const int MaxCrosswalkBytes = 4 * 1024 * 1024;
    private const int MaxLoadObservationBytes = 8 * 1024 * 1024;
    private const int MaxTargetInventoryBytes = 8 * 1024 * 1024;
    private const int MaxImageBytes = CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.MaximumImageBytes;
    private const string RoslynIdentity = "Microsoft.CodeAnalysis, Version=5.12.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
    private const string RoslynCSharpIdentity = "Microsoft.CodeAnalysis.CSharp, Version=5.12.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";

    internal static bool SupportsRunManifestSchema(string? command, string? schema) =>
        command == "classify-analyzer-roles" && schema == "circuitweave.8080-captured-run/v5" ||
        command == "classify-analyzer-roles-v2" && schema == "circuitweave.8080-captured-run/v6" ||
        command == "classify-analyzer-roles-v3" && schema == CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema;

    public static int Run(string[] args) => RunForManifestSchema(args, "circuitweave.8080-captured-run/v5");

    public static int RunV2(string[] args) => RunForManifestSchema(args, "circuitweave.8080-captured-run/v6");

    public static int RunV3(string[] args) => RunForManifestSchema(args, CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema);

    private static int RunForManifestSchema(string[] args, string expectedManifestSchema)
    {
        if (args.Length != 14)
        {
            string command = expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal)
                ? "classify-analyzer-roles-v3"
                : expectedManifestSchema.EndsWith("/v6", StringComparison.Ordinal)
                    ? "classify-analyzer-roles-v2" : "classify-analyzer-roles";
            Console.Error.WriteLine($"Usage: csharp-hls {command} --run-manifest <run-manifest.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory-v1.json> --target-inventory-sha256 <external-sha256> --dotnet-root <pinned-dotnet-root> --output <new-report.json>");
            return 2;
        }

        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--target-inventory" or
                        "--target-inventory-sha256" or "--dotnet-root" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated classify-analyzer-roles option.");
            }

            string manifestPath = ExistingAbsoluteFile(options["--run-manifest"], "run manifest");
            string manifestSha = RequireSha(options["--run-manifest-sha256"], "run manifest SHA-256");
            string inventoryPath = ExistingAbsoluteFile(options["--target-inventory"], "target inventory");
            string inventorySha = RequireSha(options["--target-inventory-sha256"], "target inventory SHA-256");
            string dotnetRoot = ExistingAbsoluteDirectory(options["--dotnet-root"], ".NET root");
            string outputPath = NewAbsoluteFile(options["--output"], "output");

            byte[] manifestBytes = ReadBounded(manifestPath, MaxManifestBytes);
            RequirePin(Sha(manifestBytes), manifestSha, "Run manifest does not match the external SHA-256 pin.");
            using JsonDocument manifestDoc = ParseStrict(manifestBytes, "run manifest");
            JsonElement manifest = manifestDoc.RootElement;
            if (String(manifest, "schema") != expectedManifestSchema)
                throw new InvalidDataException("Run manifest schema does not match this reader version.");
            string runId = String(manifest, "runId");
            string manifestDirectory = Path.GetDirectoryName(manifestPath)!;
            JsonElement cscInputsPin = manifest.GetProperty("cscInputs");
            JsonElement crosswalkPin = manifest.GetProperty("cscAnalyzerCrosswalk");
            JsonElement loadPin = manifest.GetProperty("cscManagedAssemblyLoadObservation");
            JsonElement launchPin = manifest.GetProperty("cscLaunchObservation");
            JsonElement runtimeJoinPin = manifest.GetProperty("cscRuntimeLoadJoin");
            JsonElement responsePin = manifest.GetProperty("cscLaunchResponse");
            string cscInputsPath = ResolveManifestChild(manifestDirectory, String(cscInputsPin, "path"));
            string crosswalkPath = ResolveManifestChild(manifestDirectory, String(crosswalkPin, "path"));
            string loadPath = ResolveManifestChild(manifestDirectory, String(loadPin, "path"));
            string launchPath = ResolveManifestChild(manifestDirectory, String(launchPin, "path"));
            string runtimeJoinPath = ResolveManifestChild(manifestDirectory, String(runtimeJoinPin, "path"));
            string responsePath = ResolveManifestChild(manifestDirectory, String(responsePin, "path"));
            byte[] cscInputsBytes = ReadBounded(cscInputsPath, MaxInputCaptureBytes);
            byte[] crosswalkBytes = ReadBounded(crosswalkPath, MaxCrosswalkBytes);
            byte[] loadBytes = ReadBounded(loadPath, MaxLoadObservationBytes);
            byte[] launchBytes = ReadBounded(launchPath, 2 * 1024 * 1024);
            byte[] runtimeJoinBytes = ReadBounded(runtimeJoinPath, 2 * 1024 * 1024);
            byte[] responseBytes = ReadBounded(responsePath, 2 * 1024 * 1024);
            RequirePin(Sha(cscInputsBytes), String(cscInputsPin, "sha256"), "Csc input capture does not match the run manifest.");
            RequirePin(Sha(crosswalkBytes), String(crosswalkPin, "sha256"), "Csc analyzer crosswalk does not match the run manifest.");
            RequirePin(Sha(loadBytes), String(loadPin, "sha256"), "CLR load observation does not match the run manifest.");
            RequirePin(Sha(launchBytes), String(launchPin, "sha256"), "Csc launch observation does not match the run manifest.");
            RequirePin(Sha(runtimeJoinBytes), String(runtimeJoinPin, "sha256"), "Csc runtime-load join does not match the run manifest.");
            RequirePin(Sha(responseBytes), String(responsePin, "sha256"), "Csc response file does not match the run manifest.");

            byte[] inventoryBytes = ReadBounded(inventoryPath, MaxTargetInventoryBytes);
            RequirePin(Sha(inventoryBytes), inventorySha, "Target-resolved inventory does not match the external SHA-256 pin.");
            using JsonDocument inventoryDoc = ParseStrict(inventoryBytes, "target-resolved inventory");
            JsonElement inventory = inventoryDoc.RootElement;
            if (String(inventory, "schema") != "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" ||
                String(inventory, "qualification") != "DiagnosticOnly" || String(inventory, "admission") != "NotAdmitted" ||
                String(inventory, "runId") != runId || String(inventory, "runManifestSha256") != manifestSha ||
                String(inventory, "projectCaptureSha256") != String(manifest.GetProperty("sdkProjectCapture"), "sha256") ||
                String(inventory, "projectAssetsSha256") != String(manifest.GetProperty("projectAssets"), "sha256") ||
                !Bool(inventory, "projectAssetsUnchanged") || Bool(inventory, "restoreRequested") ||
                Bool(inventory, "coreCompileRequested") || Bool(inventory, "cscRequested"))
                throw new InvalidDataException("Target-resolved inventory is not a diagnostic-only inventory for this exact run and its frozen assets.");

            using JsonDocument cscInputsDoc = ParseStrict(cscInputsBytes, "Csc input capture");
            JsonElement inputRoot = cscInputsDoc.RootElement;
            if (String(inputRoot, "schema") != "circuitweave.8080-csc-input-capture/v1")
                throw new InvalidDataException("Csc input capture schema is not supported.");
            using JsonDocument crosswalkDoc = ParseStrict(crosswalkBytes, "refused Csc analyzer crosswalk");
            JsonElement crosswalk = crosswalkDoc.RootElement;
            if (String(crosswalk, "schema") != "circuitweave.8080-csc-analyzer-crosswalk-observation/v1" ||
                String(crosswalk, "status") != "Refused" || Bool(crosswalk, "accepted"))
                throw new InvalidDataException("The inherited role assertions are not from the run-bound refused crosswalk.");
            using JsonDocument loadDoc = ParseStrict(loadBytes, "CLR load observation");
            JsonElement loadObservation = loadDoc.RootElement;
            if (String(loadObservation, "schema") is not ("circuitweave.csc-managed-assembly-load-observation/v2" or
                    "circuitweave.csc-managed-assembly-load-observation/v3") ||
                loadObservation.GetProperty("processId").GetInt32() != loadPin.GetProperty("processId").GetInt32() ||
                Bool(loadObservation, "truncated") || Bool(loadObservation, "binderEventsTruncated"))
                throw new InvalidDataException("Managed-load observation is not the complete run-pinned Csc child observation.");
            if (CSharpHlsCscManagedLoadObservationV3.IsV3(loadObservation))
                CSharpHlsCscManagedLoadObservationV3.Validate(loadObservation);

            using JsonDocument launchDoc = ParseStrict(launchBytes, "Csc launch observation");
            JsonElement launch = launchDoc.RootElement;
            if (String(launch, "schema") != "circuitweave.8080-csc-launch-observation/v1" ||
                String(launch, "status") != "PinnedLaunchObserved" ||
                String(launch, "cscProcessObservation") != String(launchPin, "cscProcessObservation"))
                throw new InvalidDataException("Run-pinned Csc launch observation schema/status does not match its manifest entry.");
            JsonElement launchLoadPin = launch.GetProperty("managedAssemblyLoadObservation");
            if (String(launchLoadPin, "path") != String(loadPin, "path") ||
                String(launchLoadPin, "sha256") != String(loadPin, "sha256") ||
                launchLoadPin.GetProperty("bytes").GetInt64() != loadPin.GetProperty("bytes").GetInt64() ||
                launchLoadPin.GetProperty("processId").GetInt32() != loadPin.GetProperty("processId").GetInt32() ||
                loadObservation.GetProperty("processId").GetInt32() != loadPin.GetProperty("processId").GetInt32())
                throw new InvalidDataException("Csc launch receipt does not join the CLR load observation PID/path/SHA/bytes pinned by the run manifest.");
            JsonElement responseJoin = launch.GetProperty("response");
            if (String(responseJoin, "path") != String(responsePin, "path") ||
                String(responseJoin, "sha256") != String(responsePin, "sha256") ||
                responseJoin.GetProperty("bytes").GetInt64() != responsePin.GetProperty("bytes").GetInt64() ||
                responseBytes.LongLength != responsePin.GetProperty("bytes").GetInt64())
                throw new InvalidDataException("Csc launch receipt response path/SHA/bytes do not join the pinned stable response file.");

            using JsonDocument runtimeJoinDoc = ParseStrict(runtimeJoinBytes, "Csc runtime-load join");
            JsonElement runtimeJoin = runtimeJoinDoc.RootElement;
            if (String(runtimeJoin, "schema") != "circuitweave.8080-csc-runtime-load-join/v1" ||
                String(runtimeJoin, "qualification") != "DiagnosticOnly" ||
                runtimeJoin.GetProperty("cscChildPid").GetInt32() != loadPin.GetProperty("processId").GetInt32() ||
                String(runtimeJoin, "observationSha256") != String(loadPin, "sha256") ||
                String(runtimeJoin, "observationArtifact") != Path.GetFileName(String(loadPin, "path")) ||
                String(runtimeJoin, "responseSha256") != String(responsePin, "sha256") ||
                String(runtimeJoin, "cscToolSha256") != String(launch, "targetSha256"))
                throw new InvalidDataException("Diagnostic Csc runtime-load join does not agree with the exact launch/load/response pins.");

            V7RuntimeImageBundle? v7RuntimeBundle = expectedManifestSchema == CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema
                ? ReadAndValidateV7RuntimeImageBundle(manifestBytes, manifestSha, manifest, manifestDirectory,
                    loadBytes, runtimeJoinBytes, loadPin.GetProperty("processId").GetInt32())
                : null;

            JsonElement[] targetRows = inventory.GetProperty("analyzers").EnumerateArray().ToArray();
            JsonElement[] inheritedRows = crosswalk.GetProperty("generatorInputs").GetProperty("Analyzers").EnumerateArray().ToArray();
            string capturePath = ResolveManifestChild(manifestDirectory, String(manifest.GetProperty("sdkProjectCapture"), "path"));
            byte[] captureBytes = ReadBounded(capturePath, 32 * 1024 * 1024);
            RequirePin(Sha(captureBytes), String(manifest.GetProperty("sdkProjectCapture"), "sha256"), "SDK project capture does not match the run manifest.");
            using JsonDocument captureDoc = ParseStrict(captureBytes, "SDK project capture");
            string sdkVersion = String(captureDoc.RootElement, "sdkVersion");
            if (sdkVersion.Length is < 1 or > 32 || sdkVersion.Any(ch => !(char.IsAsciiDigit(ch) || ch == '.')))
                throw new InvalidDataException("SDK version is malformed.");
            JsonElement[] loadedImages = loadObservation.GetProperty("assemblies").EnumerateArray().ToArray();
            Dictionary<string, CSharpHlsAnalyzerPeClosureImage> roleContext = new(StringComparer.Ordinal);
            Dictionary<string, object> roleContextEvidence = new(StringComparer.Ordinal);
            foreach ((string identity, string fileName) in new[]
                     {
                         (RoslynIdentity, "Microsoft.CodeAnalysis.dll"),
                         (RoslynCSharpIdentity, "Microsoft.CodeAnalysis.CSharp.dll"),
                     })
            {
                JsonElement[] contractRows = loadedImages.Where(row => string.Equals(String(row, "identity"), identity, StringComparison.Ordinal)).ToArray();
                if (contractRows.Length != 1)
                    throw new InvalidDataException("Run-bound load observation must contain exactly one row for " + identity + ".");
                JsonElement contractRow = contractRows[0];
                if (String(contractRow, "fileCaptureStatus") != "FileBytesHashed" || String(contractRow, "loadContextName") != "Default")
                    throw new InvalidDataException("Roslyn contract image lacks a run-bound file hash or expected observed ALC.");
                string path;
                byte[] bytes;
                if (v7RuntimeBundle is not null)
                {
                    V7RuntimeBundleImage[] exactRows = v7RuntimeBundle.Rows.Where(row => string.Equals(row.Identity, identity, StringComparison.Ordinal)).ToArray();
                    if (exactRows.Length != 1)
                        throw new InvalidDataException("V7 runtime image bundle must contain exactly one exact identity row for " + identity + ".");
                    V7RuntimeBundleImage exactRow = exactRows[0];
                    if (!v7RuntimeBundle.Images.TryGetValue(exactRow.RelativePath, out ReadOnlyMemory<byte> retainedBytes))
                        throw new InvalidDataException("V7 runtime image bundle is missing the exact Roslyn contract image bytes for " + identity + ".");
                    bytes = retainedBytes.ToArray();
                    path = "runtime-image-bundle/" + exactRow.RelativePath;
                    if (bytes.LongLength != exactRow.ByteLength || !string.Equals(Sha(bytes), exactRow.Sha256, StringComparison.Ordinal) ||
                        exactRow.ByteLength != contractRow.GetProperty("fileByteLength").GetInt64() ||
                        !string.Equals(exactRow.Sha256, String(contractRow, "fileSha256"), StringComparison.Ordinal))
                        throw new InvalidDataException("V7 runtime bundle Roslyn bytes differ from the exact observation row for " + identity + ".");
                }
                else
                {
                    path = Path.GetFullPath(Path.Combine(dotnetRoot, "sdk", sdkVersion, "Roslyn", "bincore", fileName));
                    bytes = ReadBounded(path, MaxImageBytes);
                }
                string sha = Sha(bytes);
                long length = contractRow.GetProperty("fileByteLength").GetInt64();
                if (length != bytes.LongLength || !string.Equals(String(contractRow, "fileSha256"), sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Pinned SDK contract image bytes do not match the exact run-bound managed-load observation.");
                string canonicalIdentity = CanonicalIdentity(identity);
                roleContext.Add(canonicalIdentity, new CSharpHlsAnalyzerPeClosureImage(fileName, bytes, sha));
                roleContextEvidence.Add(canonicalIdentity, new
                {
                    identity,
                    path,
                    byteLength = bytes.LongLength,
                    sha256 = sha,
                    observedLoadContext = String(contractRow, "loadContextName"),
                    observationPath = String(contractRow, "location"),
                    imageSource = v7RuntimeBundle is null ? "ExactPinnedSdkPath" : "V7ManifestPinnedRuntimeImageBundle",
                });
            }

            string cscInputRoot = Path.GetDirectoryName(cscInputsPath)!;
            JsonElement[] analyzerInputs = inputRoot.GetProperty("analyzers").EnumerateArray().ToArray();
            if (analyzerInputs.Length is < 1 or > CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.MaximumClosureImages)
                throw new InvalidDataException("Analyzer input count is outside the classifier bound.");
            if (inheritedRows.Length != analyzerInputs.Length)
                throw new InvalidDataException("Refused crosswalk analyzer row count does not match the Csc input capture.");

            List<object> rows = [];
            for (int ordinal = 0; ordinal < analyzerInputs.Length; ordinal++)
            {
                JsonElement input = analyzerInputs[ordinal];
                string cscPath = String(input, "Path");
                long byteLength = input.GetProperty("bytes").GetInt64();
                string expectedSha = String(input, "Sha256").ToLowerInvariant();
                string analyzerPath = ResolveRelativeFile(cscInputRoot, cscPath);
                byte[] analyzerBytes = ReadBounded(analyzerPath, MaxImageBytes);
                if (analyzerBytes.LongLength != byteLength || !string.Equals(Sha(analyzerBytes), expectedSha, StringComparison.Ordinal))
                    throw new InvalidDataException($"Csc analyzer image does not match its captured length/SHA at ordinal {ordinal}.");

                int targetMatches = targetRows.Count(row => row.GetProperty("byteLength").GetInt64() == byteLength &&
                    string.Equals(String(row, "sha256"), expectedSha, StringComparison.OrdinalIgnoreCase));
                if (targetMatches == 0)
                    throw new InvalidDataException($"Csc analyzer image is absent from the pinned target-resolved inventory at ordinal {ordinal}.");

                JsonElement inherited = inheritedRows[ordinal];
                if (String(inherited, "CscPath") != cscPath || inherited.GetProperty("ByteLength").GetInt64() != byteLength ||
                    !string.Equals(String(inherited, "Sha256"), expectedSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Refused crosswalk role assertion does not join to Csc input row {ordinal}.");

                JsonElement[] rootLoadRows = loadedImages.Where(row => row.GetProperty("fileByteLength").GetInt64() == byteLength &&
                    string.Equals(String(row, "fileSha256"), expectedSha, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (rootLoadRows.Length != 1 || String(rootLoadRows[0], "fileCaptureStatus") != "FileBytesHashed")
                    throw new InvalidDataException($"Captured Csc analyzer image does not join one-to-one to its run-bound managed-load image row at ordinal {ordinal}.");
                JsonElement rootLoad = rootLoadRows[0];
                string rootIdentity = String(rootLoad, "identity");
                List<CSharpHlsAnalyzerPeReferenceAlias> aliases = [];
                List<object> aliasEvidence = [];
                Dictionary<string, string> aliasRequests = new(StringComparer.Ordinal);
                foreach (JsonElement binderEvent in loadObservation.GetProperty("binderEvents").EnumerateArray())
                {
                    if (binderEvent.GetProperty("eventId").GetInt32() != 291 || String(binderEvent, "eventName") != "AssemblyLoadStop") continue;
                    Dictionary<string, string> payload = ReadPayload(binderEvent);
                    if (!payload.TryGetValue("RequestingAssembly", out string? requester) || requester != rootIdentity ||
                        !payload.TryGetValue("Success", out string? success) || success != "True" ||
                        !payload.TryGetValue("AssemblyLoadContext", out string? loadContext) || !loadContext.Contains("DirectoryLoadContext", StringComparison.Ordinal) ||
                        !payload.TryGetValue("RequestingAssemblyLoadContext", out string? requesterContext) || !requesterContext.Contains("DirectoryLoadContext", StringComparison.Ordinal) ||
                        !payload.TryGetValue("AssemblyName", out string? requestedIdentity) ||
                        !payload.TryGetValue("ResultAssemblyName", out string? resultIdentity) ||
                        !payload.TryGetValue("ResultAssemblyPath", out string? resultPath))
                        continue;
                    if (!roleContext.ContainsKey(CanonicalIdentity(resultIdentity))) continue;
                    JsonElement[] resultRows = loadedImages.Where(row =>
                        String(row, "identity") == resultIdentity && String(row, "location") == resultPath).ToArray();
                    if (resultRows.Length != 1)
                        throw new InvalidDataException("Successful analyzer-context Binder event result path/identity does not join one managed-load inventory row.");
                    JsonElement resultRow = resultRows[0];
                    string resultSha = String(resultRow, "fileSha256").ToLowerInvariant();
                    long resultLength = resultRow.GetProperty("fileByteLength").GetInt64();
                    string canonicalRequest = CanonicalIdentity(requestedIdentity);
                    string canonicalResult = CanonicalIdentity(resultIdentity);
                    CSharpHlsAnalyzerPeClosureImage targetImage = roleContext[canonicalResult];
                    if (String(resultRow, "fileCaptureStatus") != "FileBytesHashed" || ResultImageMismatch(targetImage, resultLength, resultSha))
                        throw new InvalidDataException("Successful Binder event result bytes do not match the exact managed-load row.");
                    if (aliasRequests.TryGetValue(canonicalRequest, out string? previousResult))
                    {
                        if (!string.Equals(previousResult, canonicalResult, StringComparison.Ordinal))
                            throw new InvalidDataException("One analyzer requested the same assembly identity but Binder events report conflicting result identities.");
                        continue;
                    }
                    aliasRequests.Add(canonicalRequest, canonicalResult);
                    aliases.Add(new CSharpHlsAnalyzerPeReferenceAlias(
                        EventId: 291,
                        Success: true,
                        RequestingAssemblyIdentity: CanonicalIdentity(rootIdentity),
                        RequestedAssemblyIdentity: canonicalRequest,
                        TargetAssemblyIdentity: canonicalResult,
                        ResultPath: resultPath,
                        ResultByteLength: resultLength,
                        TargetSha256: resultSha));
                    aliasEvidence.Add(new
                    {
                        eventId = 291,
                        eventName = "AssemblyLoadStop",
                        success = true,
                        assemblyLoadContext = loadContext,
                        requestingAssembly = requester,
                        requestingAssemblyLoadContext = requesterContext,
                        requestedIdentity,
                        resultIdentity,
                        resultPath,
                        resultByteLength = resultLength,
                        resultSha256 = resultSha,
                    });
                }

                CSharpHlsAnalyzerPeRoleResult role = CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify(
                    cscPath, analyzerBytes, expectedSha,
                    [.. roleContext.Values], aliases);
                rows.Add(new
                {
                    ordinal,
                    cscPath,
                    byteLength,
                    sha256 = expectedSha,
                    targetResolvedImageMatchCount = targetMatches,
                    independentPeRole = role.Role,
                    independentPeReason = role.Reason,
                    roleQualification = role.Qualification,
                    roleAdmission = role.Admission,
                    inheritedRefusedCrosswalkRoleAssertion = String(inherited, "Classification"),
                    inheritedAssertionSource = "RunBoundRefusedCrosswalkV1",
                    requestingAssemblyIdentity = rootIdentity,
                    observedRoslynBindingEdgeCount = aliases.Count,
                    observedRoslynBindingEdges = aliasEvidence,
                });
            }

            object report = new
            {
                schema = "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2",
                runId,
                qualification = "DiagnosticOnly",
                admission = "NotAdmitted",
                runManifestSha256 = manifestSha,
                cscInputCaptureSha256 = String(cscInputsPin, "sha256"),
                targetResolvedAnalyzerInventorySha256 = inventorySha,
                managedLoadObservationSha256 = String(loadPin, "sha256"),
                launchJoin = new
                {
                    launchObservationSha256 = String(launchPin, "sha256"),
                    managedLoadObservationSha256 = String(loadPin, "sha256"),
                    managedLoadObservationBytes = loadPin.GetProperty("bytes").GetInt64(),
                    cscChildProcessId = loadPin.GetProperty("processId").GetInt32(),
                    responseSha256 = String(responsePin, "sha256"),
                    responseBytes = responsePin.GetProperty("bytes").GetInt64(),
                    runtimeLoadJoinSha256 = String(runtimeJoinPin, "sha256"),
                    runtimeLoadJoinChildPid = runtimeJoin.GetProperty("cscChildPid").GetInt32(),
                    runtimeLoadJoinObservationSha256 = String(runtimeJoin, "observationSha256"),
                    runtimeLoadJoinResponseSha256 = String(runtimeJoin, "responseSha256"),
                    qualification = "DiagnosticOnly",
                },
                inheritedCrosswalkStatus = "Refused",
                inheritedCrosswalkAccepted = false,
                dependencyClosure = "NotEstablished",
                sdkClosureComplete = false,
                sourceRevision = "NotEstablished",
                generatorCallbacks = "NotEstablished",
                acceptedZeroOutput = "NotEstablished",
                roleResolutionContext = new
                {
                    scope = "Exact Microsoft.CodeAnalysis contract images plus only per-requester AssemblyRef aliases evidenced by successful event 291 rows; not a dependency closure.",
                    contractImages = roleContextEvidence.Values,
                    aliasRule = "Requester identity and requested full assembly identity must match one successful event 291; no general version fallback is enabled.",
                },
                analyzerCount = rows.Count,
                rows,
                limits = new[]
                {
                    "PE role classification is independent of the inherited role assertion and uses exact Roslyn contract images plus narrowly event-bound per-requester aliases.",
                    "This bounded role-resolution context is not full analyzer dependency closure or SDK closure.",
                    "The report does not prove Csc consumed these images, generator callbacks, generated-output completeness, or accepted zero-output.",
                    "The run-bound crosswalk remains Refused/accepted=false; every result remains DiagnosticOnly/NotAdmitted.",
                },
            };

            byte[] outputBytes = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = false });
            if (outputBytes.Length > 1024 * 1024)
                throw new InvalidDataException("Role classification report exceeds its output bound.");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            using (FileStream output = new(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(outputBytes);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "DiagnosticOnly",
                admission = "NotAdmitted",
                runId,
                analyzerCount = rows.Count,
                roleContextImageCount = roleContext.Count,
                cscChildProcessId = loadPin.GetProperty("processId").GetInt32(),
                responseSha256 = String(responsePin, "sha256"),
                output = outputPath,
                outputSha256 = Sha(outputBytes),
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or
                                   ArgumentException or InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Refused",
                admission = "NotAdmitted",
                message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512],
            }));
            return 2;
        }
    }

    private static JsonDocument ParseStrict(byte[] bytes, string label)
    {
        JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicateProperties(document.RootElement))
        {
            document.Dispose();
            throw new InvalidDataException($"{label} contains a duplicate JSON property.");
        }
        return document;
    }

    private static V7RuntimeImageBundle ReadAndValidateV7RuntimeImageBundle(byte[] runManifestBytes,
        string runManifestSha256, JsonElement runManifest, string runRoot, byte[] loadObservationBytes,
        byte[] runtimeJoinBytes, int cscProcessId)
    {
        JsonElement bundlePin = runManifest.GetProperty("cscRuntimeImageBundle");
        string bundleRelativePath = String(bundlePin, "path");
        string bundlePath = ResolveManifestChild(runRoot, bundleRelativePath);
        byte[] bundleManifestBytes = ReadBounded(bundlePath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumManifestBytes);
        if (bundlePin.GetProperty("bytes").GetInt64() != bundleManifestBytes.LongLength)
            throw new InvalidDataException("Runtime image bundle manifest length differs from its v7 run-manifest pin.");
        RequirePin(Sha(bundleManifestBytes), String(bundlePin, "sha256"), "Runtime image bundle manifest SHA-256 differs from its v7 run-manifest pin.");

        using JsonDocument bundleDocument = ParseStrict(bundleManifestBytes, "runtime image bundle manifest");
        JsonElement bundleRoot = bundleDocument.RootElement;
        if (String(bundleRoot, "schema") != CSharpHlsCscRuntimeImageBundleV1Reader.Schema ||
            String(bundleRoot, "qualification") != "DiagnosticOnly" || String(bundleRoot, "admission") != "NotAdmitted" ||
            String(bundleRoot, "runId") != String(runManifest, "runId") ||
            bundleRoot.GetProperty("processId").GetInt32() != cscProcessId)
            throw new InvalidDataException("V7 runtime bundle identity does not match the pinned run and Csc process.");

        JsonElement rowsElement = bundleRoot.GetProperty("images");
        if (rowsElement.ValueKind != JsonValueKind.Array || rowsElement.GetArrayLength() is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImages)
            throw new InvalidDataException("V7 runtime image bundle inventory is empty, malformed, or over its image bound.");

        string bundleDirectory = Path.GetDirectoryName(bundlePath)!;
        Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
        List<V7RuntimeBundleImage> rows = new(rowsElement.GetArrayLength());
        long totalBytes = 0;
        foreach (JsonElement row in rowsElement.EnumerateArray())
        {
            string identity = String(row, "identity");
            string relativePath = String(row, "relativePath");
            ValidateRuntimeBundleRelativePath(relativePath);
            long byteLength = row.GetProperty("byteLength").GetInt64();
            if (byteLength is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes)
                throw new InvalidDataException("V7 runtime bundle image length is outside its bound.");
            string sha256 = RequireSha(String(row, "sha256"), "V7 runtime bundle image SHA-256");
            string imagePath = ResolveRuntimeBundleImage(bundleDirectory, relativePath);
            byte[] imageBytes = ReadBounded(imagePath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes);
            if (imageBytes.LongLength != byteLength || !string.Equals(Sha(imageBytes), sha256, StringComparison.Ordinal))
                throw new InvalidDataException("V7 runtime bundle image bytes do not match their local inventory row.");
            totalBytes = checked(totalBytes + byteLength);
            if (totalBytes > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumTotalImageBytes)
                throw new InvalidDataException("V7 runtime image bundle exceeds the aggregate byte bound.");
            if (!images.TryAdd(relativePath, imageBytes))
                throw new InvalidDataException("V7 runtime image bundle contains a duplicate relative path.");
            rows.Add(new(identity, relativePath, byteLength, sha256));
        }

        if (!CSharpHlsCapturedRunV7RuntimeImageBundleReader.TryRead(runManifestBytes, runManifestSha256,
                bundleManifestBytes, loadObservationBytes, runtimeJoinBytes, images,
                out CSharpHlsCscRuntimeImageBundleV1Result? validated, out string error) || validated is null)
            throw new InvalidDataException("V7 runtime image bundle reader refused the pinned Csc images: " + error);
        if (validated.RunId != String(runManifest, "runId") || validated.CscProcessId != cscProcessId ||
            validated.ImageCount != rows.Count || validated.DependencyClosure != "DependencyClosureNotEstablished")
            throw new InvalidDataException("V7 runtime image bundle reader returned an inconsistent run/process/inventory result.");
        return new(images, rows);
    }

    private static string ResolveRuntimeBundleImage(string bundleDirectory, string relativePath)
    {
        string path = ResolveContained(bundleDirectory, relativePath);
        for (DirectoryInfo? directory = new FileInfo(path).Directory; directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("V7 runtime image bundle refuses reparse-point ancestor paths.");
        return path;
    }

    private static void ValidateRuntimeBundleRelativePath(string relativePath)
    {
        if (relativePath.Length > 4096 || Path.IsPathRooted(relativePath) || relativePath.Contains('\\') ||
            relativePath.Split('/').Any(part => part.Length == 0 || part is "." or "..") ||
            relativePath.Any(character => char.IsControl(character) || character == ':'))
            throw new InvalidDataException("V7 runtime bundle path is not a canonical safe relative path.");
    }

    private sealed record V7RuntimeBundleImage(string Identity, string RelativePath, long ByteLength, string Sha256);
    private sealed record V7RuntimeImageBundle(IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Images,
        IReadOnlyList<V7RuntimeBundleImage> Rows);

    private static bool HasDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
                if (!seen.Add(property.Name) || HasDuplicateProperties(property.Value)) return true;
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray()) if (HasDuplicateProperties(item)) return true;
        }
        return false;
    }

    private static Dictionary<string, string> ReadPayload(JsonElement binderEvent)
    {
        JsonElement namesElement = binderEvent.GetProperty("payloadNames");
        JsonElement valuesElement = binderEvent.GetProperty("payloadValues");
        if (namesElement.ValueKind != JsonValueKind.Array || valuesElement.ValueKind != JsonValueKind.Array ||
            namesElement.GetArrayLength() != valuesElement.GetArrayLength() || namesElement.GetArrayLength() > 64)
            throw new InvalidDataException("Binder event payload arrays are malformed or over bound.");
        Dictionary<string, string> payload = new(StringComparer.Ordinal);
        JsonElement[] names = namesElement.EnumerateArray().ToArray();
        JsonElement[] values = valuesElement.EnumerateArray().ToArray();
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i].ValueKind != JsonValueKind.String || values[i].ValueKind != JsonValueKind.String ||
                !payload.TryAdd(names[i].GetString()!, values[i].GetString()!))
                throw new InvalidDataException("Binder event payload contains invalid or duplicate names.");
        }
        return payload;
    }

    private static byte[] ReadBounded(string path, int maximum)
    {
        FileInfo info = new(path);
        if (!info.Exists || info.Length < 1 || info.Length > maximum) throw new InvalidDataException("Input file is missing or outside its byte bound: " + Path.GetFileName(path));
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Input file must not be a reparse point.");
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != info.Length || bytes.Length > maximum) throw new InvalidDataException("Input file changed while being read.");
        return bytes;
    }

    private static string ResolveManifestChild(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(p => p == ".."))
            throw new InvalidDataException("Run-manifest artifact path is unsafe.");
        return ResolveContained(root, relative);
    }

    private static string ResolveRelativeFile(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(p => p is ".." or "."))
            throw new InvalidDataException("Csc input relative path is unsafe.");
        return ResolveContained(root, relative);
    }

    private static string ResolveContained(string root, string relative)
    {
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(fullRoot, comparison)) throw new InvalidDataException("Resolved input path escaped its root.");
        return ExistingAbsoluteFile(path, "input");
    }

    private static string ExistingAbsoluteFile(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException(label + " path must be absolute.");
        string full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException(label + " file does not exist.", full);
        return full;
    }

    private static string ExistingAbsoluteDirectory(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException(label + " path must be absolute.");
        string full = Path.GetFullPath(path);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException(label + " directory does not exist.");
        return full;
    }

    private static string NewAbsoluteFile(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException(label + " path must be absolute.");
        string full = Path.GetFullPath(path);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException(label + " output already exists.");
        return full;
    }

    private static string String(JsonElement parent, string name)
    {
        JsonElement value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException("Required string field is missing: " + name);
        return value.GetString()!;
    }

    private static bool Bool(JsonElement parent, string name)
    {
        JsonElement value = parent.GetProperty(name);
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new InvalidDataException("Required Boolean field is malformed: " + name);
        return value.GetBoolean();
    }

    private static string RequireSha(string sha, string label)
    {
        if (sha.Length != 64 || !sha.All(Uri.IsHexDigit)) throw new ArgumentException(label + " must be 64 hexadecimal characters.");
        return sha.ToLowerInvariant();
    }

    private static void RequirePin(string actual, string expected, string message)
    {
        if (!string.Equals(actual, RequireSha(expected, "Expected SHA-256"), StringComparison.Ordinal)) throw new InvalidDataException(message);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string CanonicalIdentity(string identity) => identity.Replace(", ", ",", StringComparison.Ordinal);

    private static bool ResultImageMismatch(CSharpHlsAnalyzerPeClosureImage image, long byteLength, string sha256) =>
        image.Bytes.Length != byteLength || !string.Equals(Sha(image.Bytes.Span), sha256, StringComparison.OrdinalIgnoreCase);
}
