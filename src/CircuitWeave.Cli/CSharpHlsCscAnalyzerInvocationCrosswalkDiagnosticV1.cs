using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

/// <summary>
/// Reconciles Csc's exact analyzer roots with the captured project GeneratorInputs and
/// DiagnosticOnly PE roles. This report is a refusal-quality diagnostic, never admission.
/// </summary>
internal static class CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV1
{
    private const int MaxManifestBytes = 2 * 1024 * 1024;
    private const int MaxCaptureBytes = 32 * 1024 * 1024;
    private const int MaxInventoryBytes = 8 * 1024 * 1024;
    private const int MaxRoleBytes = 4 * 1024 * 1024;
    private const int MaxRows = 256;
    public const string Schema = "circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v1";

    private sealed record Image(string Path, long Bytes, string Sha256);

    public static int Run(string[] args)
    {
        const string usage = "Usage: csharp-hls csc-analyzer-invocation-crosswalk --run-manifest <manifest.json> --run-manifest-sha256 <sha256> --target-inventory <inventory.json> --target-inventory-sha256 <sha256> --role-report <roles.json> --role-report-sha256 <sha256> --output <new-report.json>";
        if (args.Length != 16) { Console.Error.WriteLine(usage); return 2; }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--target-inventory" or
                        "--target-inventory-sha256" or "--role-report" or "--role-report-sha256" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1])) throw new ArgumentException("Unknown or duplicated crosswalk option.");

            string manifestPath = ExistingAbsolute(options["--run-manifest"]);
            string manifestSha = RequireSha(options["--run-manifest-sha256"]);
            string inventoryPath = ExistingAbsolute(options["--target-inventory"]);
            string inventorySha = RequireSha(options["--target-inventory-sha256"]);
            string rolePath = ExistingAbsolute(options["--role-report"]);
            string roleSha = RequireSha(options["--role-report-sha256"]);
            string outputPath = NewAbsolute(options["--output"]);

            byte[] manifestBytes = Read(manifestPath, MaxManifestBytes);
            RequirePin(Sha(manifestBytes), manifestSha, "Run manifest SHA does not match external pin.");
            using JsonDocument manifestDoc = StrictJson(manifestBytes, "run manifest");
            JsonElement manifest = manifestDoc.RootElement;
            if (Str(manifest, "schema") != "circuitweave.8080-captured-run/v5")
                throw new InvalidDataException("Unsupported run manifest schema.");
            string runId = Str(manifest, "runId");
            string runRoot = Path.GetDirectoryName(manifestPath)!;
            JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
            JsonElement cscPin = manifest.GetProperty("cscInputs");
            byte[] projectBytes = Read(ManifestChild(runRoot, Str(projectPin, "path")), MaxCaptureBytes);
            byte[] cscBytes = Read(ManifestChild(runRoot, Str(cscPin, "path")), MaxCaptureBytes);
            VerifyManifestPin(projectBytes, projectPin, "SDK project capture");
            VerifyManifestPin(cscBytes, cscPin, "Csc input capture");

            byte[] inventoryBytes = Read(inventoryPath, MaxInventoryBytes);
            RequirePin(Sha(inventoryBytes), inventorySha, "Target inventory SHA does not match external pin.");
            using JsonDocument inventoryDoc = StrictJson(inventoryBytes, "target inventory");
            JsonElement inventory = inventoryDoc.RootElement;
            if (Str(inventory, "schema") != "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" ||
                Str(inventory, "qualification") != "DiagnosticOnly" || Str(inventory, "admission") != "NotAdmitted" ||
                Str(inventory, "runId") != runId || Str(inventory, "runManifestSha256") != manifestSha ||
                Str(inventory, "projectCaptureSha256") != Str(projectPin, "sha256") ||
                !Bool(inventory, "projectAssetsUnchanged") || Bool(inventory, "restoreRequested") ||
                Bool(inventory, "coreCompileRequested") || Bool(inventory, "cscRequested"))
                throw new InvalidDataException("Target inventory is not pinned to this exact diagnostic run.");

            byte[] roleBytes = Read(rolePath, MaxRoleBytes);
            RequirePin(Sha(roleBytes), roleSha, "PE-role report SHA does not match external pin.");
            using JsonDocument roleDoc = StrictJson(roleBytes, "PE-role report");
            JsonElement roles = roleDoc.RootElement;
            if (Str(roles, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2" ||
                Str(roles, "qualification") != "DiagnosticOnly" || Str(roles, "admission") != "NotAdmitted" ||
                Str(roles, "runId") != runId || Str(roles, "runManifestSha256") != manifestSha ||
                Str(roles, "cscInputCaptureSha256") != Str(cscPin, "sha256") ||
                Str(roles, "targetResolvedAnalyzerInventorySha256") != inventorySha)
                throw new InvalidDataException("PE-role report is not joined to this exact run and target inventory.");

            using JsonDocument projectDoc = StrictJson(projectBytes, "SDK project capture");
            JsonElement project = projectDoc.RootElement;
            if (Str(project, "schemaVersion") != "circuitweave.csharp-hls-sdk-project-capture/v7" ||
                Str(project, "status") != "CapturedSdkEvaluatedCompileItems")
                throw new InvalidDataException("Unsupported or incomplete SDK project capture.");
            JsonElement generatorInputs = project.GetProperty("snapshot").GetProperty("generatorInputs");
            List<Image> evaluatedAnalyzers = CaptureImages(generatorInputs.GetProperty("analyzers"), "analyzer");
            List<Image> evaluatedDependencies = CaptureImages(generatorInputs.GetProperty("analyzerDependencies"), "dependency");

            using JsonDocument cscDoc = StrictJson(cscBytes, "Csc input capture");
            JsonElement csc = cscDoc.RootElement;
            if (Str(csc, "schema") != "circuitweave.8080-csc-input-capture/v1")
                throw new InvalidDataException("Unsupported Csc input capture schema.");
            List<Image> cscRoots = CaptureCscImages(csc.GetProperty("analyzers"));
            JsonElement roleRows = roles.GetProperty("rows");
            JsonElement targetRows = inventory.GetProperty("analyzers");
            if (roleRows.ValueKind != JsonValueKind.Array || roleRows.GetArrayLength() != cscRoots.Count ||
                targetRows.ValueKind != JsonValueKind.Array || targetRows.GetArrayLength() > MaxRows)
                throw new InvalidDataException("Csc, role, or target analyzer row sets are malformed or do not agree.");

            List<object> rows = [];
            int matchedAnalyzerRoots = 0, matchedDependencyRoots = 0, representedRoots = 0, roleMatchedRoots = 0, unknownRoleCount = 0, ambiguousRootMappings = 0;
            for (int index = 0; index < cscRoots.Count; index++)
            {
                Image root = cscRoots[index];
                JsonElement role = roleRows[index];
                if (Int(role, "ordinal") != index || Str(role, "cscPath") != root.Path ||
                    Int(role, "byteLength") != root.Bytes || Str(role, "sha256") != root.Sha256 ||
                    Str(role, "roleQualification") != "DiagnosticOnly" || Str(role, "roleAdmission") != "NotAdmitted")
                    throw new InvalidDataException("PE-role row does not match the ordered Csc analyzer byte row.");
                string roleName = Str(role, "independentPeRole");
                if (roleName == "Unknown") unknownRoleCount++;
                else if (roleName is not ("DiagnosticAnalyzer" or "SourceGenerator" or "GeneratorSupportDependency"))
                    throw new InvalidDataException("Unknown PE-role category.");

                Image[] analyzerMatches = evaluatedAnalyzers.Where(x => SameImage(x, root)).ToArray();
                Image[] dependencyMatches = evaluatedDependencies.Where(x => SameImage(x, root)).ToArray();
                if (analyzerMatches.Length + dependencyMatches.Length > 0) representedRoots++;
                if (analyzerMatches.Length > 1 || dependencyMatches.Length > 1 ||
                    analyzerMatches.Length > 0 && dependencyMatches.Length > 0) ambiguousRootMappings++;
                int targetMatches = targetRows.EnumerateArray().Count(x => Int(x, "byteLength") == root.Bytes &&
                    Str(x, "sha256") == root.Sha256);
                if (analyzerMatches.Length > 0) matchedAnalyzerRoots++;
                if (dependencyMatches.Length > 0) matchedDependencyRoots++;
                string disposition = roleName switch
                {
                    "SourceGenerator" => analyzerMatches.Length == 1 ? "InputCaptured" : analyzerMatches.Length > 1 ? "AmbiguousInput" : "RequiredInputMissing",
                    "GeneratorSupportDependency" => dependencyMatches.Length == 1 ? "DependencyCaptured" : dependencyMatches.Length > 1 ? "AmbiguousDependency" : "RequiredDependencyMissing",
                    "DiagnosticAnalyzer" => analyzerMatches.Length == 1 ? "AnalyzerInputCaptured" : analyzerMatches.Length > 1 ? "AmbiguousAnalyzerInput" : "RequiredAnalyzerInputMissing",
                    _ => "RoleUnknown"
                };
                if (targetMatches > 0 && disposition is "InputCaptured" or "DependencyCaptured" or "AnalyzerInputCaptured")
                    roleMatchedRoots++;
                rows.Add(new
                {
                    ordinal = index, cscPath = root.Path, byteLength = root.Bytes, sha256 = root.Sha256,
                    peRole = roleName, peRoleReason = Str(role, "independentPeReason"),
                    targetResolvedImageMatchCount = targetMatches,
                    evaluatedGeneratorAnalyzerMatchCount = analyzerMatches.Length,
                    evaluatedAnalyzerDependencyMatchCount = dependencyMatches.Length,
                    evaluatedAnalyzerPaths = analyzerMatches.Select(x => x.Path).ToArray(),
                    evaluatedDependencyPaths = dependencyMatches.Select(x => x.Path).ToArray(),
                    generatorExecutionDisposition = disposition
                });
            }

            bool projectCoverageComplete = roleMatchedRoots == cscRoots.Count && unknownRoleCount == 0 && ambiguousRootMappings == 0;
            var report = new
            {
                schema = Schema, qualification = "DiagnosticOnly", admission = "NotAdmitted",
                status = projectCoverageComplete ? "CompleteDiagnosticCrosswalk" : "Incomplete",
                runId, runManifestSha256 = manifestSha,
                projectCaptureSha256 = Str(projectPin, "sha256"), cscInputCaptureSha256 = Str(cscPin, "sha256"),
                targetInventorySha256 = inventorySha, roleReportSha256 = roleSha,
                cscAnalyzerRowsCoverage = cscRoots.Count > 0 ? "Complete" : "Incomplete",
                evaluatedProjectAnalyzerCoverage = projectCoverageComplete ? "Complete" : "Incomplete",
                dependencyClosure = "NotEstablished", sdkClosureComplete = false,
                cscAnalyzerRootCount = cscRoots.Count,
                evaluatedGeneratorAnalyzerInputCount = evaluatedAnalyzers.Count,
                evaluatedAnalyzerDependencyCount = evaluatedDependencies.Count,
                cscRootsRepresentedByProjectInputs = representedRoots,
                rootsMatchedToEvaluatedAnalyzerInputs = matchedAnalyzerRoots,
                rootsMatchedToEvaluatedDependencyInputs = matchedDependencyRoots,
                rootsMissingFromEvaluatedGeneratorInputs = cscRoots.Count - representedRoots,
                rootsMissingFromRoleCorrectEvaluatedInputs = cscRoots.Count - roleMatchedRoots,
                ambiguousRootMappingCount = ambiguousRootMappings,
                unknownPeRoleCount = unknownRoleCount,
                rows
            };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            using (FileStream stream = new(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(output); stream.Flush(flushToDisk: true); }
            Console.WriteLine($"DiagnosticOnly analyzer invocation crosswalk run={runId} roots={cscRoots.Count} evaluatedAnalyzerMatches={matchedAnalyzerRoots} evaluatedDependencyMatches={matchedDependencyRoots} unknownRoles={unknownRoleCount} status={report.status} output={outputPath} bytes={output.Length} sha256={Sha(output)}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or JsonException or FormatException or
            UnauthorizedAccessException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512] }));
            return 2;
        }
    }

    private static List<Image> CaptureImages(JsonElement rows, string label)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > MaxRows)
            throw new InvalidDataException("Evaluated " + label + " row set is malformed or over bound.");
        List<Image> images = [];
        foreach (JsonElement row in rows.EnumerateArray())
        {
            string path = Str(row, "path"), sha = RequireSha(Str(row, "sha256"));
            byte[] imageBytes = Convert.FromBase64String(Str(row, "base64"));
            if (imageBytes.Length <= 0 || Sha(imageBytes) != sha || !SafeRelative(path))
                throw new InvalidDataException("Evaluated image path/bytes/SHA is invalid.");
            images.Add(new(path, imageBytes.LongLength, sha));
        }
        return images;
    }

    private static List<Image> CaptureCscImages(JsonElement rows)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaxRows)
            throw new InvalidDataException("Csc analyzer rows are malformed or over bound.");
        List<Image> images = [];
        foreach (JsonElement row in rows.EnumerateArray())
        {
            string path = Str(row, "Path");
            long bytes = Int(row, "bytes");
            string sha = RequireSha(Str(row, "Sha256"));
            if (bytes <= 0 || !SafeRelative(path)) throw new InvalidDataException("Csc analyzer path/size is invalid.");
            images.Add(new(path, bytes, sha));
        }
        return images;
    }

    private static bool SameImage(Image a, Image b) => a.Bytes == b.Bytes && a.Sha256 == b.Sha256;
    private static bool SafeRelative(string value) => value.Length is > 0 and <= 4096 && !Path.IsPathRooted(value) &&
        value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).All(x => x is not ("." or ".."));
    private static string ManifestChild(string root, string relative)
    {
        if (!SafeRelative(relative)) throw new InvalidDataException("Run manifest child path is unsafe.");
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!child.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Run manifest child escaped its run root.");
        return child;
    }
    private static string ExistingAbsolute(string path) => Path.IsPathFullyQualified(path) && File.Exists(path) ? Path.GetFullPath(path) : throw new ArgumentException("Input must be an existing absolute file.");
    private static string NewAbsolute(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Output must be an absolute path.");
        string full = Path.GetFullPath(path);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException("Output already exists.");
        return full;
    }
    private static byte[] Read(string path, int max)
    {
        FileInfo info = new(path);
        if (!info.Exists || info.Length < 1 || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Input is missing, a reparse point, or outside byte bound: " + Path.GetFileName(path));
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != info.Length || bytes.Length > max) throw new InvalidDataException("Input changed while being read.");
        return bytes;
    }
    private static JsonDocument StrictJson(byte[] bytes, string label)
    {
        JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        if (HasDuplicate(document.RootElement)) { document.Dispose(); throw new InvalidDataException(label + " has duplicate JSON properties."); }
        return document;
    }
    private static bool HasDuplicate(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicate(property.Value)) return true;
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicate(item)) return true;
        return false;
    }
    private static void VerifyManifestPin(byte[] bytes, JsonElement pin, string label)
    {
        if (pin.TryGetProperty("bytes", out JsonElement size) && (!size.TryGetInt64(out long n) || n != bytes.Length) ||
            Sha(bytes) != RequireSha(Str(pin, "sha256"))) throw new InvalidDataException(label + " does not match manifest pins.");
    }
    private static string Str(JsonElement value, string name) => value.GetProperty(name).ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetProperty(name).GetString()) ? value.GetProperty(name).GetString()! : throw new InvalidDataException("Missing required string: " + name);
    private static long Int(JsonElement value, string name) => value.GetProperty(name).TryGetInt64(out long number) ? number : throw new InvalidDataException("Malformed integer: " + name);
    private static bool Bool(JsonElement value, string name) => value.GetProperty(name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Malformed boolean: " + name) };
    private static string RequireSha(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new ArgumentException("SHA-256 must contain 64 hex digits.");
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void RequirePin(string actual, string expected, string message) { if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(message); }
}

/// <summary>
/// Versioned exact-run join for the PE role-set classifier. Keeps the v1 command and
/// report closed; this v2 route can refine diagnostics but never admits generator inputs.
/// </summary>
internal static class CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV2
{
    private const int MaxInputBytes = 8 * 1024 * 1024;
    private const int MaxRows = 256;
    private const string Schema = "circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v2";

    private sealed record Root(string Path, long Bytes, string Sha256);

    public static int Run(string[] args)
    {
        const string usage = "Usage: csharp-hls csc-analyzer-invocation-crosswalk-v2 --run-manifest <manifest.json> --run-manifest-sha256 <sha256> --target-inventory <inventory.json> --target-inventory-sha256 <sha256> --role-report <roles-v2.json> --role-report-sha256 <sha256> --role-set-report <role-set-report.json> --role-set-report-sha256 <sha256> --output <new-report.json>";
        if (args.Length != 20) { Console.Error.WriteLine(usage); return 2; }
        string? tempRoot = null;
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or
                    "--target-inventory" or "--target-inventory-sha256" or
                    "--role-report" or "--role-report-sha256" or
                    "--role-set-report" or "--role-set-report-sha256" or "--output") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated crosswalk-v2 option.");
            }

            string manifestPath = ExistingAbsolute(options["--run-manifest"]);
            string manifestSha = RequireSha(options["--run-manifest-sha256"]);
            string inventoryPath = ExistingAbsolute(options["--target-inventory"]);
            string inventorySha = RequireSha(options["--target-inventory-sha256"]);
            string rolePath = ExistingAbsolute(options["--role-report"]);
            string roleSha = RequireSha(options["--role-report-sha256"]);
            string roleSetPath = ExistingAbsolute(options["--role-set-report"]);
            string roleSetSha = RequireSha(options["--role-set-report-sha256"]);
            string outputPath = NewAbsolute(options["--output"]);

            byte[] manifestBytes = Read(manifestPath, 2 * 1024 * 1024);
            RequirePin(Sha(manifestBytes), manifestSha, "Run manifest SHA does not match external pin.");
            using JsonDocument manifestDoc = StrictJson(manifestBytes, "run manifest");
            JsonElement manifest = manifestDoc.RootElement;
            if (Str(manifest, "schema") != "circuitweave.8080-captured-run/v5")
                throw new InvalidDataException("Unsupported run manifest schema.");
            string runId = Str(manifest, "runId");
            string runRoot = Path.GetDirectoryName(manifestPath)!;
            JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
            JsonElement cscPin = manifest.GetProperty("cscInputs");
            byte[] cscBytes = Read(ManifestChild(runRoot, Str(cscPin, "path")), 32 * 1024 * 1024);
            VerifyManifestPin(cscBytes, cscPin, "Csc input capture");
            using JsonDocument cscDoc = StrictJson(cscBytes, "Csc input capture");
            JsonElement csc = cscDoc.RootElement;
            if (Str(csc, "schema") != "circuitweave.8080-csc-input-capture/v1")
                throw new InvalidDataException("Unsupported Csc input capture schema.");
            Root[] cscRoots = CscRoots(csc.GetProperty("analyzers"));

            byte[] inventoryBytes = Read(inventoryPath, MaxInputBytes);
            RequirePin(Sha(inventoryBytes), inventorySha, "Target inventory SHA does not match external pin.");
            using JsonDocument inventoryDoc = StrictJson(inventoryBytes, "target inventory");
            JsonElement inventory = inventoryDoc.RootElement;
            if (Str(inventory, "schema") != "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" ||
                Str(inventory, "qualification") != "DiagnosticOnly" || Str(inventory, "admission") != "NotAdmitted" ||
                Str(inventory, "runId") != runId || Str(inventory, "runManifestSha256") != manifestSha ||
                Str(inventory, "projectCaptureSha256") != Str(projectPin, "sha256") ||
                !Bool(inventory, "projectAssetsUnchanged") || Bool(inventory, "restoreRequested") ||
                Bool(inventory, "coreCompileRequested") || Bool(inventory, "cscRequested"))
                throw new InvalidDataException("Target inventory is not pinned to this exact diagnostic run.");

            byte[] roleBytes = Read(rolePath, MaxInputBytes);
            RequirePin(Sha(roleBytes), roleSha, "PE-role evidence report SHA does not match external pin.");
            using JsonDocument roleDoc = StrictJson(roleBytes, "PE-role evidence report");
            JsonElement roleReport = roleDoc.RootElement;
            if (Str(roleReport, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2" ||
                Str(roleReport, "qualification") != "DiagnosticOnly" || Str(roleReport, "admission") != "NotAdmitted" ||
                Str(roleReport, "runId") != runId || Str(roleReport, "runManifestSha256") != manifestSha ||
                Str(roleReport, "cscInputCaptureSha256") != Str(cscPin, "sha256") ||
                Str(roleReport, "targetResolvedAnalyzerInventorySha256") != inventorySha)
                throw new InvalidDataException("PE-role evidence is not joined to this exact run and target inventory.");

            byte[] roleSetBytes = Read(roleSetPath, MaxInputBytes);
            RequirePin(Sha(roleSetBytes), roleSetSha, "Role-set report SHA does not match external pin.");
            using JsonDocument roleSetDoc = StrictJson(roleSetBytes, "PE role-set report");
            JsonElement roleSet = roleSetDoc.RootElement;
            if (Str(roleSet, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1" ||
                Str(roleSet, "qualification") != "DiagnosticOnly" || Str(roleSet, "admission") != "NotAdmitted" ||
                Str(roleSet, "runId") != runId || Str(roleSet, "runManifestSha256") != manifestSha ||
                Str(roleSet, "cscInputCaptureSha256") != Str(cscPin, "sha256") ||
                Str(roleSet, "roleReportSha256") != roleSha)
                throw new InvalidDataException("Role-set report is not joined to the exact run, Csc capture and PE-role evidence report.");
            if (roleSet.TryGetProperty("refusedCount", out JsonElement refusedCount) &&
                    (!refusedCount.TryGetInt32(out int refused) || refused != 0) ||
                roleSet.TryGetProperty("status", out JsonElement reportStatus) &&
                    reportStatus.ValueKind == JsonValueKind.String && reportStatus.GetString() == "Refused")
                throw new InvalidDataException("Top-level PE role-set report is Refused or contains refused classifications.");

            JsonElement roleRows = roleReport.GetProperty("rows");
            JsonElement setRows = roleSet.GetProperty("rows");
            if (roleRows.ValueKind != JsonValueKind.Array || setRows.ValueKind != JsonValueKind.Array ||
                roleRows.GetArrayLength() != cscRoots.Length || setRows.GetArrayLength() != cscRoots.Length ||
                setRows.GetArrayLength() > MaxRows)
                throw new InvalidDataException("Role, role-set and Csc ordered row sets do not agree.");

            object[] adapterRows = new object[cscRoots.Length];
            object[] roleSetRows = new object[cscRoots.Length];
            int roleSetComplete = 0, roleSetIncomplete = 0, roleSetAmbiguous = 0, roleSetUnknown = 0;
            for (int index = 0; index < cscRoots.Length; index++)
            {
                Root root = cscRoots[index];
                JsonElement evidence = roleRows[index];
                JsonElement set = setRows[index];
                if (Str(set, "Schema") != "circuitweave.csharp-hls-analyzer-pe-role-set-classification/v2" ||
                    Str(set, "Qualification") != "DiagnosticOnly" || Str(set, "Admission") != "NotAdmitted")
                    throw new InvalidDataException("Role-set row schema, qualification or admission is unsupported.");
                if (Int(evidence, "ordinal") != index || Str(evidence, "cscPath") != root.Path ||
                    Int(evidence, "byteLength") != root.Bytes || Str(evidence, "sha256") != root.Sha256 ||
                    Str(evidence, "roleQualification") != "DiagnosticOnly" || Str(evidence, "roleAdmission") != "NotAdmitted")
                    throw new InvalidDataException("PE-role evidence row does not match the ordered Csc analyzer byte row.");
                string classification = Str(set, "Classification");
                string path = Str(set, "Path");
                string sha = RequireSha(Str(set, "Sha256"));
                // This role-set-v2 report does not include byteLength. Its nested roleReportSha256
                // joins the inventory-bound PE-role report above, whose ordered rows do include it.
                if (path != root.Path || sha != root.Sha256)
                    throw new InvalidDataException("Role-set row does not match the ordered Csc analyzer byte row.");
                if (classification is not ("Complete" or "Partial" or "Unknown" or "Refused"))
                    throw new InvalidDataException("Unsupported role-set classification.");
                JsonElement roleNames = set.GetProperty("Roles");
                if (roleNames.ValueKind != JsonValueKind.Array || roleNames.GetArrayLength() > 8)
                    throw new InvalidDataException("Role-set role list is malformed or over bound.");
                string[] names = roleNames.EnumerateArray().Select(value =>
                    value.ValueKind == JsonValueKind.String ? value.GetString()! :
                        throw new InvalidDataException("Role-set role must be a string.")).ToArray();
                if (names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                    names.Any(name => name is not ("DiagnosticAnalyzer" or "SourceGenerator")))
                    throw new InvalidDataException("Role-set contains an unknown or duplicate Roslyn role.");
                string effectiveRole = names.Length == 1 ? names[0] : "Unknown";
                bool fullyResolved = classification == "Complete" && names.Length == 1;
                if (fullyResolved) roleSetComplete++; else roleSetIncomplete++;
                if (names.Length > 1) roleSetAmbiguous++;
                if (names.Length == 0 || classification is "Unknown" or "Refused") roleSetUnknown++;
                adapterRows[index] = new
                {
                    ordinal = index, cscPath = root.Path, byteLength = root.Bytes, sha256 = root.Sha256,
                    roleQualification = "DiagnosticOnly", roleAdmission = "NotAdmitted",
                    independentPeRole = effectiveRole,
                    independentPeReason = "RoleSetV2/" + Str(set, "Reason")
                };
                roleSetRows[index] = new
                {
                    ordinal = index, cscPath = root.Path, byteLength = root.Bytes, sha256 = root.Sha256,
                    roles = names, effectiveRole = effectiveRole, classification,
                    reason = Str(set, "Reason"), roleComplete = fullyResolved
                };
            }

            tempRoot = Path.Combine(Path.GetTempPath(), "cw-analyzer-crosswalk-v2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            byte[] adapterBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2",
                qualification = "DiagnosticOnly", admission = "NotAdmitted", runId,
                runManifestSha256 = manifestSha, cscInputCaptureSha256 = Str(cscPin, "sha256"),
                targetResolvedAnalyzerInventorySha256 = inventorySha, rows = adapterRows
            });
            string adapterPath = Path.Combine(tempRoot, "derived-role-report.json");
            string legacyReportPath = Path.Combine(tempRoot, "crosswalk-v1.json");
            File.WriteAllBytes(adapterPath, adapterBytes);
            string[] legacyArgs =
            [
                "csharp-hls", "csc-analyzer-invocation-crosswalk",
                "--run-manifest", manifestPath, "--run-manifest-sha256", manifestSha,
                "--target-inventory", inventoryPath, "--target-inventory-sha256", inventorySha,
                "--role-report", adapterPath, "--role-report-sha256", Sha(adapterBytes),
                "--output", legacyReportPath
            ];
            if (CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV1.Run(legacyArgs) != 0)
                throw new InvalidDataException("The v1 exact-run crosswalk rejected the derived role-set projection.");
            using JsonDocument legacyDoc = StrictJson(Read(legacyReportPath, 4 * 1024 * 1024), "derived v1 crosswalk");
            JsonElement legacy = legacyDoc.RootElement;
            JsonElement legacyRows = legacy.GetProperty("rows");
            if (legacyRows.GetArrayLength() != roleSetRows.Length)
                throw new InvalidDataException("Derived v1 crosswalk row count changed unexpectedly.");
            object[] enrichedRows = new object[roleSetRows.Length];
            for (int i = 0; i < enrichedRows.Length; i++)
                enrichedRows[i] = new { roleSet = roleSetRows[i], generatorInputCrosswalk = legacyRows[i] };

            bool roleComplete = roleSetComplete == cscRoots.Length &&
                roleSetIncomplete == 0 && roleSetAmbiguous == 0 && roleSetUnknown == 0;
            bool coverageComplete = roleComplete && Str(legacy, "status") == "CompleteDiagnosticCrosswalk";
            var report = new
            {
                schema = Schema, qualification = "DiagnosticOnly", admission = "NotAdmitted",
                status = coverageComplete ? "CompleteDiagnosticCrosswalkV2" : "Incomplete",
                runId, runManifestSha256 = manifestSha, cscInputCaptureSha256 = Str(cscPin, "sha256"),
                targetInventorySha256 = inventorySha, peRoleEvidenceReportSha256 = roleSha,
                roleSetReportSha256 = roleSetSha,
                cscAnalyzerRootCount = cscRoots.Length,
                roleSetCompleteRootCount = roleSetComplete,
                roleSetIncompleteRootCount = roleSetIncomplete,
                roleSetAmbiguousRootCount = roleSetAmbiguous,
                roleSetUnknownRootCount = roleSetUnknown,
                rootsMissingFromEvaluatedGeneratorInputs = Int(legacy, "rootsMissingFromEvaluatedGeneratorInputs"),
                rootsMissingFromRoleCorrectEvaluatedInputs = Int(legacy, "rootsMissingFromRoleCorrectEvaluatedInputs"),
                ambiguousRootMappingCount = Int(legacy, "ambiguousRootMappingCount"),
                dependencyClosure = "NotEstablished", sdkClosureComplete = false,
                roleSetRows = enrichedRows,
                diagnosticCrosswalkV1 = legacy
            };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            string parent = Path.GetDirectoryName(outputPath)!;
            Directory.CreateDirectory(parent);
            string staging = Path.Combine(parent, "." + Path.GetFileName(outputPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(output); stream.Flush(flushToDisk: true); }
                File.Move(staging, outputPath);
            }
            finally { if (File.Exists(staging)) File.Delete(staging); }
            Console.WriteLine($"DiagnosticOnly analyzer invocation crosswalk v2 run={runId} roots={cscRoots.Length} roleSetComplete={roleSetComplete} roleSetIncomplete={roleSetIncomplete} status={report.status} output={outputPath} bytes={output.Length} sha256={Sha(output)}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or JsonException or FormatException or
            UnauthorizedAccessException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512] }));
            return 2;
        }
        finally
        {
            if (tempRoot is not null && Directory.Exists(tempRoot))
            {
                string full = Path.GetFullPath(tempRoot);
                string basePath = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(basePath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                    Directory.Delete(full, recursive: true);
            }
        }
    }

    private static Root[] CscRoots(JsonElement rows)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > MaxRows)
            throw new InvalidDataException("Csc analyzer rows are malformed or over bound.");
        return rows.EnumerateArray().Select(row =>
        {
            string path = Str(row, "Path"), sha = RequireSha(Str(row, "Sha256"));
            long bytes = Int(row, "bytes");
            if (bytes <= 0 || !SafeRelative(path)) throw new InvalidDataException("Csc analyzer path/size is invalid.");
            return new Root(path, bytes, sha);
        }).ToArray();
    }

    private static bool SafeRelative(string value) => value.Length is > 0 and <= 4096 && !Path.IsPathRooted(value) &&
        value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).All(part => part is not ("." or ".."));
    private static string ManifestChild(string root, string relative)
    {
        if (!SafeRelative(relative)) throw new InvalidDataException("Run manifest child path is unsafe.");
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!child.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Run manifest child escaped its run root.");
        return child;
    }
    private static string ExistingAbsolute(string path) => Path.IsPathFullyQualified(path) && File.Exists(path) ? Path.GetFullPath(path) : throw new ArgumentException("Input must be an existing absolute file.");
    private static string NewAbsolute(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Output must be an absolute path.");
        string full = Path.GetFullPath(path);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException("Output already exists.");
        return full;
    }
    private static byte[] Read(string path, int max)
    {
        FileInfo info = new(path);
        if (!info.Exists || info.Length < 1 || info.Length > max || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Input is missing, a reparse point, or outside byte bound: " + Path.GetFileName(path));
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != info.Length || bytes.Length > max) throw new InvalidDataException("Input changed while being read.");
        return bytes;
    }
    private static JsonDocument StrictJson(byte[] bytes, string label)
    {
        JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 40 });
        if (HasDuplicate(document.RootElement)) { document.Dispose(); throw new InvalidDataException(label + " has duplicate JSON properties."); }
        return document;
    }
    private static bool HasDuplicate(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject()) if (!names.Add(property.Name) || HasDuplicate(property.Value)) return true;
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (JsonElement item in value.EnumerateArray()) if (HasDuplicate(item)) return true;
        return false;
    }
    private static void VerifyManifestPin(byte[] bytes, JsonElement pin, string label)
    {
        if (pin.TryGetProperty("bytes", out JsonElement size) && (!size.TryGetInt64(out long n) || n != bytes.Length) ||
            Sha(bytes) != RequireSha(Str(pin, "sha256"))) throw new InvalidDataException(label + " does not match manifest pins.");
    }
    private static string Str(JsonElement value, string name) => value.GetProperty(name).ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetProperty(name).GetString()) ? value.GetProperty(name).GetString()! : throw new InvalidDataException("Missing required string: " + name);
    private static long Int(JsonElement value, string name) => value.GetProperty(name).TryGetInt64(out long number) ? number : throw new InvalidDataException("Malformed integer: " + name);
    private static bool Bool(JsonElement value, string name) => value.GetProperty(name).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Malformed boolean: " + name) };
    private static string RequireSha(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigit) ? value.ToLowerInvariant() : throw new ArgumentException("SHA-256 must contain 64 hex digits.");
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void RequirePin(string actual, string expected, string message) { if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(message); }
}
