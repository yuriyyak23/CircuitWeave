using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsRuntimeBindingClosureCommand
{
    private const int MaxManifestBytes = 2 * 1024 * 1024;
    private const int MaxCaptureBytes = 4 * 1024 * 1024;
    private const int MaxInventoryBytes = 8 * 1024 * 1024;
    private const int MaxRoleReportBytes = 4 * 1024 * 1024;
    private const int MaxObservationBytes = 8 * 1024 * 1024;
    private const long MaxTotalImageBytes = 512L * 1024 * 1024;
    private const int MaxProjectCaptureBytes = 32 * 1024 * 1024;
    private const int MaxProjectAssetsBytes = 128 * 1024 * 1024;

    internal static bool SupportsRunManifestSchema(string? command, string? schema) =>
        command == "runtime-binding-closure" && schema == "circuitweave.8080-captured-run/v5" ||
        command == "runtime-binding-closure-v2" && schema == "circuitweave.8080-captured-run/v6" ||
        command == "runtime-binding-closure-v3" && schema == CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema;

    public static int Run(string[] args) => RunForManifestSchema(args, "circuitweave.8080-captured-run/v5");

    public static int RunV2(string[] args) => RunForManifestSchema(args, "circuitweave.8080-captured-run/v6");

    public static int RunV3(string[] args) => RunForManifestSchema(args, CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema);

    private static int RunForManifestSchema(string[] args, string expectedManifestSchema)
    {
        if (args.Length != 18)
        {
            string command = expectedManifestSchema.EndsWith("/v7", StringComparison.Ordinal)
                ? "runtime-binding-closure-v3" : expectedManifestSchema.EndsWith("/v6", StringComparison.Ordinal)
                    ? "runtime-binding-closure-v2" : "runtime-binding-closure";
            Console.Error.WriteLine($"Usage: csharp-hls {command} --run-manifest <manifest.json> --run-manifest-sha256 <external-sha256> --target-inventory <inventory.json> --target-inventory-sha256 <external-sha256> --role-report <roles.json> --role-report-sha256 <external-sha256> --dotnet-root <absolute-sdk-root> --output <new-report.json>");
            return 2;
        }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--target-inventory" or
                        "--target-inventory-sha256" or "--role-report" or "--role-report-sha256" or "--dotnet-root" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated runtime-binding-closure option.");
            }
            string manifestPath = AbsoluteFile(options["--run-manifest"], "run manifest");
            string manifestSha = ShaText(options["--run-manifest-sha256"], "run manifest SHA-256");
            string inventoryPath = AbsoluteFile(options["--target-inventory"], "target inventory");
            string inventorySha = ShaText(options["--target-inventory-sha256"], "target inventory SHA-256");
            string rolePath = AbsoluteFile(options["--role-report"], "role report");
            string roleSha = ShaText(options["--role-report-sha256"], "role report SHA-256");
            string dotnetRoot = AbsoluteDirectory(options["--dotnet-root"], ".NET root");
            string outputPath = NewAbsoluteFile(options["--output"]);

            byte[] manifestBytes = ReadBounded(manifestPath, MaxManifestBytes);
            RequirePin(Sha(manifestBytes), manifestSha, "Run manifest does not match the external pin.");
            using JsonDocument manifestDoc = ParseStrict(manifestBytes, "run manifest");
            JsonElement manifest = manifestDoc.RootElement;
            if (Str(manifest, "schema") != expectedManifestSchema)
                throw new InvalidDataException("Unsupported captured-run schema.");
            string runId = Str(manifest, "runId");
            string runRoot = Path.GetDirectoryName(manifestPath)!;
            JsonElement inputPin = manifest.GetProperty("cscInputs");
            JsonElement loadPin = manifest.GetProperty("cscManagedAssemblyLoadObservation");
            JsonElement joinPin = manifest.GetProperty("cscRuntimeLoadJoin");
            JsonElement launchPin = manifest.GetProperty("cscLaunchObservation");
            string inputPath = ManifestChild(runRoot, Str(inputPin, "path"));
            string loadPath = ManifestChild(runRoot, Str(loadPin, "path"));
            string joinPath = ManifestChild(runRoot, Str(joinPin, "path"));
            string launchPath = ManifestChild(runRoot, Str(launchPin, "path"));
            byte[] inputBytes = ReadBounded(inputPath, MaxCaptureBytes);
            byte[] loadBytes = ReadBounded(loadPath, MaxObservationBytes);
            byte[] joinBytes = ReadBounded(joinPath, 2 * 1024 * 1024);
            byte[] launchBytes = ReadBounded(launchPath, 2 * 1024 * 1024);
            PinManifestArtifact(inputBytes, inputPin, "Csc input capture");
            PinManifestArtifact(loadBytes, loadPin, "managed-load observation");
            PinManifestArtifact(joinBytes, joinPin, "runtime-load join");
            PinManifestArtifact(launchBytes, launchPin, "Csc launch observation");

            V6TargetInputsValidation? v6TargetInputs = null;
            V7RuntimeImageData? retainedRuntimeImageData = null;
            if (expectedManifestSchema == "circuitweave.8080-captured-run/v6")
                v6TargetInputs = ValidateV6SameRunTargetInputs(manifest, runRoot, manifestBytes, inputBytes);
            else if (expectedManifestSchema == CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema)
            {
                retainedRuntimeImageData = ValidateV7SameRunTargetInputs(manifest, runRoot, manifestBytes, inputBytes);
                v6TargetInputs = retainedRuntimeImageData.TargetInputs;
            }

            byte[] inventoryBytes = ReadBounded(inventoryPath, MaxInventoryBytes);
            RequirePin(Sha(inventoryBytes), inventorySha, "Target-resolved inventory does not match its external pin.");
            using JsonDocument inventoryDoc = ParseStrict(inventoryBytes, "target-resolved inventory");
            JsonElement inventory = inventoryDoc.RootElement;
            if (Str(inventory, "schema") != "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" ||
                Str(inventory, "qualification") != "DiagnosticOnly" || Str(inventory, "admission") != "NotAdmitted" ||
                Str(inventory, "runId") != runId || Str(inventory, "runManifestSha256") != manifestSha ||
                Str(inventory, "projectCaptureSha256") != Str(manifest.GetProperty("sdkProjectCapture"), "sha256") ||
                Str(inventory, "projectAssetsSha256") != Str(manifest.GetProperty("projectAssets"), "sha256") ||
                !Bool(inventory, "projectAssetsUnchanged") || Bool(inventory, "restoreRequested") ||
                Bool(inventory, "coreCompileRequested") || Bool(inventory, "cscRequested"))
                throw new InvalidDataException("Target inventory is not the exact run-bound diagnostic inventory.");

            byte[] roleBytes = ReadBounded(rolePath, MaxRoleReportBytes);
            RequirePin(Sha(roleBytes), roleSha, "PE-role report does not match its external pin.");
            using JsonDocument roleDoc = ParseStrict(roleBytes, "PE-role report");
            JsonElement roleReport = roleDoc.RootElement;
            if (Str(roleReport, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2" ||
                Str(roleReport, "runId") != runId || Str(roleReport, "runManifestSha256") != manifestSha ||
                Str(roleReport, "cscInputCaptureSha256") != Str(inputPin, "sha256") ||
                Str(roleReport, "targetResolvedAnalyzerInventorySha256") != inventorySha ||
                Str(roleReport, "admission") != "NotAdmitted")
                throw new InvalidDataException("PE-role report is not tied to this exact run, Csc capture and target inventory.");

            using JsonDocument inputDoc = ParseStrict(inputBytes, "Csc input capture");
            JsonElement input = inputDoc.RootElement;
            if (Str(input, "schema") != "circuitweave.8080-csc-input-capture/v1")
                throw new InvalidDataException("Unsupported Csc input capture schema.");
            using JsonDocument loadDoc = ParseStrict(loadBytes, "managed-load observation");
            JsonElement load = loadDoc.RootElement;
            if (Str(load, "schema") is not ("circuitweave.csc-managed-assembly-load-observation/v2" or
                    "circuitweave.csc-managed-assembly-load-observation/v3") ||
                Str(load, "qualification") != "DiagnosticOnly" || Int(load, "processId") != Int(loadPin, "processId") ||
                Bool(load, "truncated") || Int(load, "assemblyCount") != load.GetProperty("assemblies").GetArrayLength())
                throw new InvalidDataException("Managed-load observation is not complete and run-pinned.");
            if (CSharpHlsCscManagedLoadObservationV3.IsV3(load))
                CSharpHlsCscManagedLoadObservationV3.Validate(load);
            bool eventTruncated = Bool(load, "binderEventsTruncated");
            JsonElement binderEvents = load.GetProperty("binderEvents");
            if (binderEvents.ValueKind != JsonValueKind.Array || binderEvents.GetArrayLength() > CSharpHlsRuntimeBindingClosureDiagnosticV1.MaximumEvents)
                throw new InvalidDataException("Binder event array is malformed or over bound.");

            using JsonDocument launchDoc = ParseStrict(launchBytes, "Csc launch observation");
            JsonElement launch = launchDoc.RootElement;
            if (Str(launch, "schema") != "circuitweave.8080-csc-launch-observation/v1" || Str(launch, "status") != "PinnedLaunchObserved" ||
                Str(launch, "cscProcessObservation") != Str(launchPin, "cscProcessObservation"))
                throw new InvalidDataException("Csc launch observation does not match the run manifest.");
            JsonElement launchLoad = launch.GetProperty("managedAssemblyLoadObservation");
            if (Str(launchLoad, "path") != Str(loadPin, "path") || Str(launchLoad, "sha256") != Str(loadPin, "sha256") ||
                Int(launchLoad, "bytes") != Int(loadPin, "bytes") || Int(launchLoad, "processId") != Int(loadPin, "processId"))
                throw new InvalidDataException("Csc launch does not join exact managed-load observation pins.");
            JsonElement response = launch.GetProperty("response");
            JsonElement manifestResponse = manifest.GetProperty("cscLaunchResponse");
            if (Str(response, "path") != Str(manifestResponse, "path") || Str(response, "sha256") != Str(manifestResponse, "sha256") ||
                Int(response, "bytes") != Int(manifestResponse, "bytes"))
                throw new InvalidDataException("Csc launch response pin disagrees with the run manifest.");

            using JsonDocument joinDoc = ParseStrict(joinBytes, "runtime-load join");
            JsonElement join = joinDoc.RootElement;
            if (Str(join, "schema") != "circuitweave.8080-csc-runtime-load-join/v1" ||
                Str(join, "qualification") != "DiagnosticOnly" || Str(join, "status") != "CapturedAnalyzerImagesObservedInPinnedCscChild" ||
                Int(join, "cscChildPid") != Int(loadPin, "processId") ||
                Str(join, "observationSha256") != Str(loadPin, "sha256") ||
                Str(join, "responseSha256") != Str(manifestResponse, "sha256"))
                throw new InvalidDataException("Runtime-load join does not bind this Csc child and observation.");

            JsonElement cscAnalyzers = input.GetProperty("analyzers");
            JsonElement targetAnalyzers = inventory.GetProperty("analyzers");
            JsonElement roleRows = roleReport.GetProperty("rows");
            if (cscAnalyzers.ValueKind != JsonValueKind.Array || targetAnalyzers.ValueKind != JsonValueKind.Array ||
                cscAnalyzers.GetArrayLength() is 0 or > CSharpHlsRuntimeBindingClosureDiagnosticV1.MaximumRoots ||
                roleRows.ValueKind != JsonValueKind.Array || roleRows.GetArrayLength() != cscAnalyzers.GetArrayLength())
                throw new InvalidDataException("Csc analyzer, role and target inventory rows are malformed or over bound.");
            if (v6TargetInputs is not null) ValidateV6InventoryRows(targetAnalyzers, v6TargetInputs.TargetAnalyzerRows);

            string targetRoot = dotnetRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            List<CSharpHlsRuntimeBindingImage> loadImages = [];
            List<object> loadedImageResults = [];
            long totalImageBytes = 0;
            int loadedRowIndex = 0;
            foreach (JsonElement row in load.GetProperty("assemblies").EnumerateArray())
            {
                string identity = Str(row, "identity");
                string observedPath = Str(row, "location");
                long length = Int(row, "fileByteLength");
                string sha = ShaText(Str(row, "fileSha256"), "Assembly.Location SHA-256");
                string? alc = NullableStr(row, "loadContextName");
                string candidatePath = "unresolved";
                bool hashValid = false, identityValid = false;
                IReadOnlyList<string> references = [];
                string? failure = null;
                try
                {
                    byte[] imageBytes;
                    if (retainedRuntimeImageData is not null)
                    {
                        if (loadedRowIndex >= retainedRuntimeImageData.Rows.Length)
                            throw new InvalidDataException("Retained v7 runtime-image rows are shorter than the load observation.");
                        V7RuntimeImageRow bundleRow = retainedRuntimeImageData.Rows[loadedRowIndex];
                        if (bundleRow.Identity != identity || bundleRow.ObservedPath != observedPath ||
                            bundleRow.ByteLength != length || !IdentityEquals(bundleRow.Sha256, sha))
                            throw new InvalidDataException("Retained v7 runtime-image row differs from the ordered Csc load observation.");
                        if (!retainedRuntimeImageData.Images.TryGetValue(bundleRow.RelativePath, out ReadOnlyMemory<byte> retained))
                            throw new InvalidDataException("Retained v7 Csc runtime-image bytes are missing.");
                        candidatePath = "csc-runtime-image-bundle/" + bundleRow.RelativePath;
                        imageBytes = retained.ToArray();
                    }
                    else
                    {
                        candidatePath = ResolveImagePath(observedPath, runRoot, dotnetRoot, manifest);
                        imageBytes = ReadBounded(candidatePath, CSharpHlsRuntimeBindingClosureDiagnosticV1.MaximumImageBytes);
                    }
                    totalImageBytes = checked(totalImageBytes + imageBytes.LongLength);
                    if (totalImageBytes > MaxTotalImageBytes) throw new InvalidDataException("Total rehashed runtime image bytes exceeded the bound.");
                    hashValid = imageBytes.LongLength == length && Sha(imageBytes) == sha;
                    if (!hashValid) failure = "FileBytePinMismatch";
                    if (hashValid)
                    {
                        string metadataIdentity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(imageBytes);
                        identityValid = IdentityEquals(metadataIdentity, identity);
                        if (!identityValid) failure = "MetadataIdentityMismatch";
                        if (identityValid) references = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyReferences(imageBytes);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or BadImageFormatException)
                {
                    failure = ex.Message.Length <= 200 ? ex.Message : ex.Message[..200];
                }
                loadImages.Add(new(identity, observedPath, length, sha, alc, references, hashValid, identityValid));
                loadedImageResults.Add(new { identity, observedPath, byteLength = length, sha256 = sha, loadedImageAlc = alc, rehashedPath = candidatePath,
                    byteHashVerified = hashValid, metadataIdentityVerified = identityValid, assemblyReferenceCount = references.Count, failure });
                loadedRowIndex++;
            }

            List<CSharpHlsRuntimeBindingImage> roots = [];
            List<object> rootResults = [];
            List<string> roleAmbiguities = [];
            for (int i = 0; i < cscAnalyzers.GetArrayLength(); i++)
            {
                JsonElement cscRow = cscAnalyzers[i];
                string relative = Str(cscRow, "Path");
                long bytes = Int(cscRow, "bytes");
                string sha = ShaText(Str(cscRow, "Sha256"), "Csc analyzer SHA-256");
                JsonElement roleRow = roleRows[i];
                if (Int(roleRow, "ordinal") != i || Str(roleRow, "cscPath") != relative || Int(roleRow, "byteLength") != bytes ||
                    !IdentityEquals(Str(roleRow, "sha256"), sha))
                    throw new InvalidDataException("PE-role report analyzer rows do not exactly match the ordered Csc inputs.");
                string role = Str(roleRow, "independentPeRole");
                if (role is not ("DiagnosticAnalyzer" or "SourceGenerator" or "Unknown"))
                    throw new InvalidDataException("PE-role report contains an unsupported classification.");
                if (role == "Unknown") roleAmbiguities.Add($"ordinal={i};path={relative};reason={Str(roleRow, "independentPeReason")}");
                if (!relative.StartsWith("analyzer/", StringComparison.Ordinal) || relative.Split('/').Any(s => s is "" or "." or ".."))
                    throw new InvalidDataException("Csc analyzer path is not a safe exact analyzer-relative path.");
                string mappedTargetPath;
                if (v6TargetInputs is not null)
                {
                    if (i >= v6TargetInputs.CscRootPaths.Length)
                        throw new InvalidDataException("Validated v6 Csc root list is shorter than the ordered Csc inputs.");
                    mappedTargetPath = v6TargetInputs.CscRootPaths[i];
                }
                else
                {
                    mappedTargetPath = Path.GetFullPath(Path.Combine(dotnetRoot, relative["analyzer/".Length..].Replace('/', Path.DirectorySeparatorChar)));
                    if (!mappedTargetPath.StartsWith(targetRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                        throw new InvalidDataException("Mapped target analyzer path escaped the pinned SDK root.");
                }
                JsonElement[] exactTargets = targetAnalyzers.EnumerateArray().Where(t =>
                    PathEquals(Str(t, "fullPath"), mappedTargetPath) && Int(t, "byteLength") == bytes && IdentityEquals(Str(t, "sha256"), sha)).ToArray();
                if (exactTargets.Length != 1)
                    throw new InvalidDataException($"Csc analyzer row {i} does not have exactly one path/length/SHA target inventory match.");
                string capturedPath = SafeChild(runRoot, "csc-inputs/" + relative);
                byte[] rootBytes = ReadBounded(capturedPath, CSharpHlsRuntimeBindingClosureDiagnosticV1.MaximumImageBytes);
                if (rootBytes.LongLength != bytes || Sha(rootBytes) != sha)
                    throw new InvalidDataException($"Csc analyzer captured bytes changed for row {i}.");
                string identity = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyIdentity(rootBytes);
                string[] rootRefs = CSharpHlsRuntimeBindingClosureDiagnosticV1.ReadAssemblyReferences(rootBytes).ToArray();
                CSharpHlsRuntimeBindingImage[] loadedMatches = loadImages.Where(x => x.ByteLength == bytes && IdentityEquals(x.Sha256, sha) && IdentityEquals(x.Identity, identity)).ToArray();
                if (loadedMatches.Length != 1) roleAmbiguities.Add($"ordinal={i};loadedRootImageMatches={loadedMatches.Length}");
                CSharpHlsRuntimeBindingImage root = loadedMatches.Length == 1
                    ? loadedMatches[0] with { References = rootRefs, ByteHashVerified = true, MetadataIdentityVerified = true }
                    : new(identity, mappedTargetPath, bytes, sha, null, rootRefs, true, true);
                roots.Add(root);
                rootResults.Add(new { ordinal = i, cscPath = relative, targetPath = mappedTargetPath, byteLength = bytes, sha256 = sha,
                    identity, role, loadedRootMatches = loadedMatches.Length, loadedImageAlc = root.LoadContext, exactTargetInventoryJoin = true });
            }

            List<CSharpHlsRuntimeBindingEvent> events = [];
            int eventIndex = 0;
            foreach (JsonElement raw in binderEvents.EnumerateArray())
            {
                int eventId = checked((int)Int(raw, "eventId"));
                string eventName = Str(raw, "eventName");
                JsonElement names = raw.GetProperty("payloadNames"), values = raw.GetProperty("payloadValues");
                if (names.ValueKind != JsonValueKind.Array || values.ValueKind != JsonValueKind.Array || names.GetArrayLength() != values.GetArrayLength() || names.GetArrayLength() > 32)
                    throw new InvalidDataException("Binder event payload arrays are invalid or over bound.");
                Dictionary<string, string> payload = new(StringComparer.Ordinal);
                for (int i = 0; i < names.GetArrayLength(); i++)
                {
                    string name = names[i].GetString() ?? throw new InvalidDataException("Binder payload name is null.");
                    string value = values[i].GetString() ?? throw new InvalidDataException("Binder payload value is null.");
                    if (!payload.TryAdd(name, value)) throw new InvalidDataException("Binder payload has duplicate names.");
                }
                CSharpHlsRuntimeBindingClosureDiagnosticV1.ValidateBinderPayloadFields(eventId, payload.Keys.ToArray());
                string requested = payload.GetValueOrDefault("AssemblyName", string.Empty);
                string requester = payload.GetValueOrDefault("RequestingAssembly", string.Empty);
                bool success = eventId == 291 ? bool.TryParse(payload.GetValueOrDefault("Success"), out bool parsed) && parsed
                    : eventId == 292 && CSharpHlsRuntimeBindingClosureDiagnosticV1.IsSuccessfulResolutionAttempt(
                        payload.GetValueOrDefault("Result", string.Empty));
                events.Add(new(eventIndex++, eventId, eventName, requester,
                    payload.GetValueOrDefault("RequestingAssemblyLoadContext", string.Empty), requested,
                    payload.GetValueOrDefault("AssemblyLoadContext", string.Empty), success,
                    payload.GetValueOrDefault("ResultAssemblyName", string.Empty), payload.GetValueOrDefault("ResultAssemblyPath", string.Empty),
                    CSharpHlsCscManagedLoadObservationV3.IsV3(load) ? NullableStr(raw, "activityId") : null,
                    CSharpHlsCscManagedLoadObservationV3.IsV3(load) ? NullableStr(raw, "relatedActivityId") : null));
            }

            CSharpHlsRuntimeBindingClosureResult graph = CSharpHlsRuntimeBindingClosureDiagnosticV1.Analyze(
                roots, loadImages, events, eventTruncated, roleAmbiguities);
            var report = new
            {
                schema = CSharpHlsRuntimeBindingClosureDiagnosticV1.Schema,
                qualification = "DiagnosticOnly", admission = "NotAdmitted", status = graph.Status,
                closureComplete = false,
                sdkClosureComplete = false,
                dependencyClosure = "NotEstablished",
                generatorCallbacks = "NotEstablished", acceptedZeroOutput = "NotEstablished",
                runId, runManifestSha256 = manifestSha,
                cscInputCaptureSha256 = Str(inputPin, "sha256"),
                cscInputCaptureBytesSha256 = Sha(inputBytes),
                managedLoadObservationSha256 = Str(loadPin, "sha256"),
                runtimeLoadJoinSha256 = Str(joinPin, "sha256"), cscLaunchObservationSha256 = Str(launchPin, "sha256"),
                targetInventorySha256 = inventorySha, roleReportSha256 = roleSha,
                cscChildPid = Int(loadPin, "processId"), binderEventCount = events.Count,
                binderEventTruncated = eventTruncated, cscAnalyzerRootCount = roots.Count,
                rehashedLoadedImageCount = loadImages.Count(x => x.ByteHashVerified && x.MetadataIdentityVerified),
                loadedImages = loadedImageResults, analyzerRoots = rootResults,
                rootCount = graph.RootCount, reachableImageCount = graph.ReachableImageCount,
                joinedEdgeCount = graph.JoinedEdgeCount, edges = graph.Edges, events = graph.Events,
                incompleteReasons = graph.IncompleteReasons,
                limitations = new[]
                {
                    "CLR AssemblyLoad Location hashes are on-disk bytes, not mapped-image proof or Csc-read proof.",
                    "V3 failed resolution stages are scoped to a request only when one ActivityId has exactly one matching start and successful stop with identical request identity and ALC fields; uncorrelated stages remain incomplete.",
                    "The report preserves event ALC separately from the result image ALC joined by exact result path and identity.",
                    "A diagnostic runtime bind graph does not establish generator callbacks/output completeness or satisfy CWHLS1017.",
                    "This report does not change sdkClosureComplete, crosswalk status, admission, or signed generator evidence."
                }
            };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            using (FileStream stream = new(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(output);
                stream.Flush(flushToDisk: true);
            }
            Console.WriteLine($"DiagnosticOnly runtime binding graph run={runId} roots={roots.Count} events={events.Count} rehashed={graph.ReachableImageCount} edges={graph.JoinedEdgeCount} status={graph.Status} closureComplete=false output={outputPath} sha256={Sha(output)} bytes={output.Length}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or JsonException or UnauthorizedAccessException or OverflowException or BadImageFormatException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512] }));
            return 2;
        }
    }

    private static string ResolveImagePath(string observed, string runRoot, string dotnetRoot, JsonElement manifest)
    {
        string fullObserved = Path.GetFullPath(observed);
        if (File.Exists(fullObserved) && (ContainedBy(fullObserved, runRoot) || ContainedBy(fullObserved, dotnetRoot))) return fullObserved;
        const string staged = "\\staged-sdk-closure\\";
        int marker = observed.IndexOf(staged, StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            string suffix = observed[(marker + staged.Length)..];
            string candidate = Path.GetFullPath(Path.Combine(dotnetRoot, suffix));
            string root = dotnetRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (candidate.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && File.Exists(candidate)) return candidate;
        }
        string hookMarker = "\\csc-load-hook\\";
        if (observed.Contains(hookMarker, StringComparison.OrdinalIgnoreCase))
        {
            string hookRelative = Str(manifest.GetProperty("cscLoadHookAssembly"), "path");
            string hookPath = ManifestChild(runRoot, hookRelative);
            if (File.Exists(hookPath)) return hookPath;
        }
        throw new InvalidDataException("Observed image path could not be safely mapped under the pinned run or SDK root.");
    }

    private static V6TargetInputsValidation ValidateV6SameRunTargetInputs(JsonElement manifest, string runRoot,
        byte[] manifestBytes, byte[] cscInputBytes)
    {
        JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
        JsonElement assetsPin = manifest.GetProperty("projectAssets");
        JsonElement targetPin = manifest.GetProperty("cscTargetInputCapture");
        string projectPath = ManifestChild(runRoot, Str(projectPin, "path"));
        string assetsPath = ManifestChild(runRoot, Str(assetsPin, "path"));
        string targetPath = ManifestChild(runRoot, Str(targetPin, "path"));
        byte[] projectBytes = ReadBounded(projectPath, MaxProjectCaptureBytes);
        byte[] assetsBytes = ReadBounded(assetsPath, MaxProjectAssetsBytes);
        byte[] targetBytes = ReadBounded(targetPath, CSharpHlsSameRunTargetInputsV1Reader.MaximumArtifactBytes);
        PinManifestArtifact(projectBytes, projectPin, "SDK project capture");
        PinManifestArtifact(assetsBytes, assetsPin, "project assets");
        PinManifestArtifact(targetBytes, targetPin, "same-run target input capture");

        using JsonDocument targetDocument = ParseStrict(targetBytes, "same-run target input capture");
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> images = ReadTargetInputImageBundle(
            targetDocument.RootElement, runRoot);
        CSharpHlsSameRunTargetInputsPinsV1 pins = new CSharpHlsSameRunTargetInputsPinsV1(
            Str(manifest, "runId"), Sha(manifestBytes), manifestBytes.Length,
            Str(projectPin, "sha256"), projectBytes.Length,
            Str(assetsPin, "sha256"), assetsBytes.Length,
            Str(manifest.GetProperty("cscInputs"), "sha256"), cscInputBytes.Length,
            Str(targetPin, "sha256"), targetBytes.Length);
        if (!CSharpHlsSameRunTargetInputsV1Reader.TryRead(manifestBytes, projectBytes, assetsBytes,
                cscInputBytes, targetBytes, images, pins, out CSharpHlsSameRunTargetInputsResultV1? result,
                out string error) || result is null)
            throw new InvalidDataException("Same-run v6 target/Csc byte join refused: " + error);
        if (result.Qualification != "DiagnosticOnly" || result.Admission != "NotAdmitted" ||
            result.CscAnalyzerRootCount == 0 || result.CscRootsMatchedByBytes != result.CscAnalyzerRootCount ||
            !result.TargetsCompletedBeforeCsc)
            throw new InvalidDataException("Same-run v6 target/Csc join lacks exact diagnostic root coverage.");

        JsonElement cscRoots = targetDocument.RootElement.GetProperty("cscInvocation").GetProperty("analyzerRoots");
        string[] rootPaths = cscRoots.EnumerateArray().Select(row => Str(row, "fullPath")).ToArray();
        List<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> targetAnalyzerRows = [];
        HashSet<string> seenPaths = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (JsonElement target in targetDocument.RootElement.GetProperty("targets").EnumerateArray())
        foreach (JsonElement item in target.GetProperty("items").EnumerateArray())
        {
            if (Str(item, "itemKind") != "Analyzer") continue;
            string path = Str(item, "fullPath");
            if (!seenPaths.Add(path)) continue;
            targetAnalyzerRows.Add(new(path, Int(item, "byteLength"), ShaText(Str(item, "sha256"), "same-run target analyzer SHA-256")));
        }
        if (rootPaths.Length != result.CscAnalyzerRootCount)
            throw new InvalidDataException("Same-run v6 Csc root paths do not match the validated root count.");
        return new(rootPaths, targetAnalyzerRows.ToArray());
    }

    private static V7RuntimeImageData ValidateV7SameRunTargetInputs(JsonElement manifest, string runRoot,
        byte[] manifestBytes, byte[] cscInputBytes)
    {
        JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
        JsonElement assetsPin = manifest.GetProperty("projectAssets");
        JsonElement targetPin = manifest.GetProperty("cscTargetInputCapture");
        JsonElement bundlePin = manifest.GetProperty("cscRuntimeImageBundle");
        JsonElement loadPin = manifest.GetProperty("cscManagedAssemblyLoadObservation");
        JsonElement joinPin = manifest.GetProperty("cscRuntimeLoadJoin");
        string projectPath = ManifestChild(runRoot, Str(projectPin, "path"));
        string assetsPath = ManifestChild(runRoot, Str(assetsPin, "path"));
        string targetPath = ManifestChild(runRoot, Str(targetPin, "path"));
        string bundlePath = ManifestChild(runRoot, Str(bundlePin, "path"));
        string loadPath = ManifestChild(runRoot, Str(loadPin, "path"));
        string joinPath = ManifestChild(runRoot, Str(joinPin, "path"));
        byte[] projectBytes = ReadBounded(projectPath, MaxProjectCaptureBytes);
        byte[] assetsBytes = ReadBounded(assetsPath, MaxProjectAssetsBytes);
        byte[] targetBytes = ReadBounded(targetPath, CSharpHlsSameRunTargetInputsV1Reader.MaximumArtifactBytes);
        byte[] bundleBytes = ReadBounded(bundlePath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumManifestBytes);
        byte[] loadBytes = ReadBounded(loadPath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumObservationBytes);
        byte[] joinBytes = ReadBounded(joinPath, 2 * 1024 * 1024);
        PinManifestArtifact(projectBytes, projectPin, "SDK project capture");
        PinManifestArtifact(assetsBytes, manifest.GetProperty("projectAssets"), "project assets");
        PinManifestArtifact(targetBytes, targetPin, "same-run v7 target input capture");
        PinManifestArtifact(bundleBytes, bundlePin, "same-run v7 runtime-image bundle");
        PinManifestArtifact(loadBytes, loadPin, "same-run v7 managed-load observation");
        PinManifestArtifact(joinBytes, joinPin, "same-run v7 runtime-load join");

        using JsonDocument targetImageDocument = ParseStrict(targetBytes, "same-run v7 target input capture");
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> targetImages = ReadTargetInputImageBundle(targetImageDocument.RootElement, runRoot);
        using JsonDocument bundleDocument = ParseStrict(bundleBytes, "same-run v7 runtime-image bundle");
        JsonElement rows = bundleDocument.RootElement.GetProperty("images");
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImages)
            throw new InvalidDataException("Same-run v7 runtime-image rows are malformed or over bound.");
        string bundleDirectory = Path.GetDirectoryName(bundlePath)!;
        Dictionary<string, ReadOnlyMemory<byte>> runtimeImages = new(StringComparer.Ordinal);
        List<V7RuntimeImageRow> runtimeRows = new(rows.GetArrayLength());
        long totalRuntimeImageBytes = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            string relative = Str(row, "relativePath");
            if (!relative.StartsWith("images/", StringComparison.Ordinal) || relative.Contains('\\') ||
                relative.Split('/').Any(part => part.Length == 0 || part is "." or ".."))
                throw new InvalidDataException("Same-run v7 runtime-image path is not a canonical bundle-relative path.");
            long byteLength = Int(row, "byteLength");
            if (byteLength is < 1 or > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes)
                throw new InvalidDataException("Same-run v7 runtime image exceeds the per-image byte bound.");
            string imagePath = SafeChild(bundleDirectory, relative);
            byte[] imageBytes = ReadBounded(imagePath, CSharpHlsCscRuntimeImageBundleV1Reader.MaximumImageBytes);
            if (imageBytes.LongLength != byteLength || Sha(imageBytes) != ShaText(Str(row, "sha256"), "runtime image SHA-256"))
                throw new InvalidDataException("Same-run v7 runtime-image file differs from its manifest row.");
            totalRuntimeImageBytes = checked(totalRuntimeImageBytes + imageBytes.LongLength);
            if (totalRuntimeImageBytes > CSharpHlsCscRuntimeImageBundleV1Reader.MaximumTotalImageBytes)
                throw new InvalidDataException("Same-run v7 runtime-image bundle exceeds its aggregate byte bound.");
            runtimeImages.Add(relative, imageBytes);
            runtimeRows.Add(new(Str(row, "identity"), Str(row, "observedPath"), relative, byteLength,
                ShaText(Str(row, "sha256"), "runtime image SHA-256")));
        }

        CSharpHlsSameRunTargetInputsPinsV1 pins = new CSharpHlsSameRunTargetInputsPinsV1(Str(manifest, "runId"), Sha(manifestBytes), manifestBytes.Length,
            Str(projectPin, "sha256"), projectBytes.Length,
            Str(manifest.GetProperty("projectAssets"), "sha256"), assetsBytes.Length,
            Str(manifest.GetProperty("cscInputs"), "sha256"), cscInputBytes.Length,
            Str(targetPin, "sha256"), targetBytes.Length);
        string targetInputSchema = Str(targetImageDocument.RootElement, "schema");
        CSharpHlsSameRunTargetInputsResultV1? sameRun;
        string error;
        bool accepted = targetInputSchema switch
        {
            CSharpHlsSameRunTargetInputsV1Reader.Schema =>
                CSharpHlsSameRunTargetInputsV1Reader.TryReadV2(manifestBytes, projectBytes, assetsBytes,
                    cscInputBytes, targetBytes, bundleBytes, loadBytes, joinBytes, targetImages, runtimeImages,
                    pins, out sameRun, out error),
            "circuitweave.csharp-hls-csc-target-input-capture/v2" =>
                CSharpHlsSameRunTargetInputsV1Reader.TryReadV3(manifestBytes, projectBytes, assetsBytes,
                    cscInputBytes, targetBytes, bundleBytes, loadBytes, joinBytes, targetImages, runtimeImages,
                    pins, out sameRun, out error),
            _ => throw new InvalidDataException("Same-run v7 target sidecar schema is unsupported.")
        };
        if (!accepted || sameRun is null)
            throw new InvalidDataException("Same-run v7 target/Csc/runtime-image join refused: " + error);
        if (sameRun.Qualification != "DiagnosticOnly" || sameRun.Admission != "NotAdmitted" ||
            sameRun.CscAnalyzerRootCount == 0 || sameRun.CscRootsMatchedByBytes != sameRun.CscAnalyzerRootCount ||
            !sameRun.TargetsCompletedBeforeCsc)
            throw new InvalidDataException("Same-run v7 target/Csc join lacks exact diagnostic root coverage.");

        using JsonDocument targetDocument = ParseStrict(targetBytes, "same-run v7 target input capture");
        JsonElement targetCapture = targetDocument.RootElement;
        string[] rootPaths = targetCapture.GetProperty("cscInvocation").GetProperty("analyzerRoots")
            .EnumerateArray().Select(row => Str(row, "fullPath")).ToArray();
        List<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> targetAnalyzerRows = [];
        HashSet<string> seenPaths = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (JsonElement target in targetCapture.GetProperty("targets").EnumerateArray())
        {
        if (targetInputSchema == "circuitweave.csharp-hls-csc-target-input-capture/v2" &&
            Str(target, "name") != "BeforeCoreCompile") continue;
        foreach (JsonElement item in target.GetProperty("items").EnumerateArray())
        {
            if (Str(item, "itemKind") != "Analyzer") continue;
            string path = Str(item, "fullPath");
            if (!seenPaths.Add(path)) continue;
            targetAnalyzerRows.Add(new(path, Int(item, "byteLength"), ShaText(Str(item, "sha256"), "same-run target analyzer SHA-256")));
        }
        }
        if (rootPaths.Length != sameRun.CscAnalyzerRootCount)
            throw new InvalidDataException("Same-run v7 Csc root paths do not match the validated root count.");
        return new(new(rootPaths, targetAnalyzerRows.ToArray()), runtimeImages, runtimeRows.ToArray());
    }

    private static void ValidateV6InventoryRows(JsonElement inventoryRows,
        IReadOnlyList<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> expectedRows)
    {
        if (inventoryRows.GetArrayLength() != expectedRows.Count)
            throw new InvalidDataException("V6 target inventory analyzer rows do not match the manifest-pinned same-run target capture.");
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        for (int i = 0; i < expectedRows.Count; i++)
        {
            JsonElement actual = inventoryRows[i];
            CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin expected = expectedRows[i];
            if (!comparer.Equals(Str(actual, "fullPath"), expected.FullPath) || Int(actual, "byteLength") != expected.ByteLength ||
                !IdentityEquals(Str(actual, "sha256"), expected.Sha256))
                throw new InvalidDataException($"V6 target inventory row {i} does not match the exact same-run target image bytes/path.");
        }
    }

    private static IReadOnlyDictionary<string, ReadOnlyMemory<byte>> ReadTargetInputImageBundle(
        JsonElement targetCapture, string runRoot)
    {
        HashSet<string> paths = new(StringComparer.Ordinal);
        AddCapturePath(targetCapture.GetProperty("project"));
        AddCapturePath(targetCapture.GetProperty("projectAssets"));
        AddCapturePath(targetCapture.GetProperty("producerIdentity"));
        foreach (JsonElement target in targetCapture.GetProperty("targets").EnumerateArray())
            foreach (JsonElement item in target.GetProperty("items").EnumerateArray())
                AddCapturePath(item);
        foreach (JsonElement root in targetCapture.GetProperty("cscInvocation").GetProperty("analyzerRoots").EnumerateArray())
            AddCapturePath(root);

        Dictionary<string, ReadOnlyMemory<byte>> images = new(StringComparer.Ordinal);
        long totalBytes = 0;
        foreach (string relative in paths)
        {
            if (!relative.StartsWith("inputs/", StringComparison.Ordinal))
                throw new InvalidDataException("Same-run target image is outside the expected bundle root.");
            string path = SafeChild(runRoot, "csc-target-input-images/" + relative);
            byte[] bytes = ReadBounded(path, CSharpHlsSameRunTargetInputsV1Reader.MaximumImageBytes);
            totalBytes = checked(totalBytes + bytes.LongLength);
            if (totalBytes > 256L * 1024 * 1024)
                throw new InvalidDataException("Same-run target image bundle exceeds the aggregate byte limit.");
            images.Add(relative, bytes);
        }
        return images;

        void AddCapturePath(JsonElement row)
        {
            string relative = Str(row, "capturedPath");
            if (!paths.Add(relative))
                throw new InvalidDataException("Same-run target image bundle contains a duplicate path.");
        }
    }

    private sealed record V6TargetInputsValidation(string[] CscRootPaths,
        IReadOnlyList<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> TargetAnalyzerRows);
    private sealed record V7RuntimeImageRow(string Identity, string ObservedPath, string RelativePath,
        long ByteLength, string Sha256);
    private sealed record V7RuntimeImageData(V6TargetInputsValidation TargetInputs,
        IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Images, V7RuntimeImageRow[] Rows);

    private static bool ContainedBy(string path, string root)
    {
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(fullRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static string SafeChild(string root, string relative)
    {
        if (Path.IsPathRooted(relative) || relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(x => x is ".." or "."))
            throw new InvalidDataException("Run-relative child path is unsafe.");
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Run-relative child escaped the run root.");
        return path;
    }

    private static string ManifestChild(string root, string relative) => SafeChild(root, relative);
    private static byte[] ReadBounded(string path, int maximum)
    {
        FileInfo info = new(path);
        if (!info.Exists || info.Length < 1 || info.Length > maximum || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Input file is absent, reparse-point, or outside byte bound: " + Path.GetFileName(path));
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != info.Length || bytes.Length > maximum) throw new InvalidDataException("Input changed while it was read.");
        return bytes;
    }
    private static JsonDocument ParseStrict(byte[] bytes, string label)
    {
        JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (HasDuplicate(doc.RootElement)) { doc.Dispose(); throw new InvalidDataException(label + " contains duplicate properties."); }
        return doc;
    }
    private static bool HasDuplicate(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty p in e.EnumerateObject()) if (!names.Add(p.Name) || HasDuplicate(p.Value)) return true;
        }
        else if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement item in e.EnumerateArray()) if (HasDuplicate(item)) return true;
        return false;
    }
    private static void PinManifestArtifact(byte[] bytes, JsonElement pin, string label)
    {
        bool lengthMismatch = pin.TryGetProperty("bytes", out JsonElement length) &&
            (!length.TryGetInt64(out long pinnedLength) || pinnedLength != bytes.Length);
        if (lengthMismatch || Sha(bytes) != ShaText(Str(pin, "sha256"), label + " SHA-256"))
            throw new InvalidDataException(label + " does not match its run-manifest byte/SHA pin.");
    }
    private static string Str(JsonElement e, string name)
    {
        JsonElement v = e.GetProperty(name);
        if (v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(v.GetString())) throw new InvalidDataException("Missing required string: " + name);
        return v.GetString()!;
    }
    private static string? NullableStr(JsonElement e, string name) => e.GetProperty(name).ValueKind == JsonValueKind.String ? e.GetProperty(name).GetString() : null;
    private static long Int(JsonElement e, string name) => e.GetProperty(name).TryGetInt64(out long v) ? v : throw new InvalidDataException("Malformed integer: " + name);
    private static bool Bool(JsonElement e, string name) => e.GetProperty(name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Malformed Boolean: " + name) };
    private static string AbsoluteFile(string path, string name)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) throw new ArgumentException(name + " must be an existing absolute file.");
        return Path.GetFullPath(path);
    }
    private static string AbsoluteDirectory(string path, string name)
    {
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path)) throw new ArgumentException(name + " must be an existing absolute directory.");
        return Path.GetFullPath(path);
    }
    private static string NewAbsoluteFile(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Output must be an absolute path.");
        string full = Path.GetFullPath(path);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException("Output already exists.");
        return full;
    }
    private static string ShaText(string value, string label) => value.Length == 64 && value.All(Uri.IsHexDigit) ? value.ToLowerInvariant() : throw new ArgumentException(label + " must be 64 hexadecimal characters.");
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void RequirePin(string actual, string expected, string message) { if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(message); }
    private static bool PathEquals(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool IdentityEquals(string a, string b) => string.Equals(a.Replace(", ", ",", StringComparison.Ordinal), b.Replace(", ", ",", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
}
