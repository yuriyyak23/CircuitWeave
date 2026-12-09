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

/// <summary>
/// Adds a separate, exact-run support-dependency disposition from the runtime binding
/// closure. This never changes the PE role result or admits the captured inputs.
/// </summary>
internal static class CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV3
{
    private const string Schema = "circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v3";
    private const int MaxBytes = 32 * 1024 * 1024;

    public static int Run(string[] args)
    {
        const string usage = "Usage: csharp-hls csc-analyzer-invocation-crosswalk-v3 --run-manifest <manifest.json> --run-manifest-sha256 <sha256> --target-inventory <inventory.json> --target-inventory-sha256 <sha256> --role-report <roles.json> --role-report-sha256 <sha256> --role-set-report <role-set.json> --role-set-report-sha256 <sha256> --runtime-closure <closure.json> --runtime-closure-sha256 <sha256> --output <new-report.json>";
        try
        {
            if (args.Length != 24) { Console.Error.WriteLine(usage); return 2; }
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (args[i] is not ("--run-manifest" or "--run-manifest-sha256" or "--target-inventory" or
                    "--target-inventory-sha256" or "--role-report" or "--role-report-sha256" or
                    "--role-set-report" or "--role-set-report-sha256" or "--runtime-closure" or
                    "--runtime-closure-sha256" or "--output") || !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated crosswalk-v3 option.");
            }
            string manifestPath = Existing(options["--run-manifest"]), manifestSha = ShaArg(options["--run-manifest-sha256"]);
            string inventoryPath = Existing(options["--target-inventory"]), inventorySha = ShaArg(options["--target-inventory-sha256"]);
            string rolePath = Existing(options["--role-report"]), roleSha = ShaArg(options["--role-report-sha256"]);
            string setPath = Existing(options["--role-set-report"]), setSha = ShaArg(options["--role-set-report-sha256"]);
            string closurePath = Existing(options["--runtime-closure"]), closureSha = ShaArg(options["--runtime-closure-sha256"]);
            string outputPath = NewOutput(options["--output"]);

            byte[] manifestBytes = Read(manifestPath);
            Pin(manifestBytes, manifestSha, "Run manifest SHA mismatch.");
            using JsonDocument manifestDoc = Strict(manifestBytes);
            JsonElement manifest = manifestDoc.RootElement;
            string manifestSchema = Get(manifest, "schema");
            if (manifestSchema is not ("circuitweave.8080-captured-run/v5" or "circuitweave.8080-captured-run/v7"))
                throw new InvalidDataException("Unsupported run manifest schema.");
            string runId = Get(manifest, "runId");
            string runRoot = Path.GetDirectoryName(manifestPath)!;
            JsonElement projectPin = manifest.GetProperty("sdkProjectCapture");
            JsonElement cscPin = manifest.GetProperty("cscInputs");
            byte[] projectCaptureBytes = Read(ManifestChild(runRoot, Get(projectPin, "path")));
            VerifyManifestArtifact(projectCaptureBytes, projectPin, "SDK project capture");
            using JsonDocument projectDoc = Strict(projectCaptureBytes);
            if (Get(projectDoc.RootElement, "schemaVersion") != "circuitweave.csharp-hls-sdk-project-capture/v7" ||
                Get(projectDoc.RootElement, "status") != "CapturedSdkEvaluatedCompileItems")
                throw new InvalidDataException("Unsupported or incomplete SDK project capture.");
            byte[] cscBytes = Read(ManifestChild(runRoot, Get(cscPin, "path")));
            VerifyManifestArtifact(cscBytes, cscPin, "Csc input capture");
            using JsonDocument cscDoc = Strict(cscBytes);
            if (Get(cscDoc.RootElement, "schema") != "circuitweave.8080-csc-input-capture/v1")
                throw new InvalidDataException("Unsupported Csc input capture.");
            JsonElement cscRows = cscDoc.RootElement.GetProperty("analyzers");
            if (cscRows.ValueKind != JsonValueKind.Array || cscRows.GetArrayLength() is < 1 or > 256)
                throw new InvalidDataException("Csc analyzer rows are malformed or outside the bound.");

            byte[] inventoryBytes = Read(inventoryPath);
            Pin(inventoryBytes, inventorySha, "Target inventory SHA mismatch.");
            using JsonDocument inventoryDoc = Strict(inventoryBytes);
            JsonElement inventory = inventoryDoc.RootElement;
            if (Get(inventory, "schema") != "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" ||
                Get(inventory, "qualification") != "DiagnosticOnly" || Get(inventory, "admission") != "NotAdmitted" ||
                Get(inventory, "runId") != runId || Get(inventory, "runManifestSha256") != manifestSha ||
                Get(inventory, "projectCaptureSha256") != Get(projectPin, "sha256") ||
                !Bool(inventory, "projectAssetsUnchanged") || Bool(inventory, "restoreRequested") ||
                Bool(inventory, "coreCompileRequested") || Bool(inventory, "cscRequested"))
                throw new InvalidDataException("Target inventory is not pinned to this exact diagnostic run.");

            byte[] roleBytes = Read(rolePath);
            Pin(roleBytes, roleSha, "PE-role report SHA mismatch.");
            using JsonDocument roleDoc = Strict(roleBytes);
            JsonElement roleReport = roleDoc.RootElement;
            if (Get(roleReport, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2" ||
                Get(roleReport, "qualification") != "DiagnosticOnly" || Get(roleReport, "admission") != "NotAdmitted" ||
                Get(roleReport, "runId") != runId || Get(roleReport, "runManifestSha256") != manifestSha ||
                Get(roleReport, "cscInputCaptureSha256") != Get(cscPin, "sha256") ||
                Get(roleReport, "targetResolvedAnalyzerInventorySha256") != inventorySha)
                throw new InvalidDataException("PE-role report is not joined to the exact run, Csc capture and target inventory.");

            byte[] setBytes = Read(setPath);
            Pin(setBytes, setSha, "Role-set report SHA mismatch.");
            using JsonDocument setDoc = Strict(setBytes);
            JsonElement setReport = setDoc.RootElement;
            if (Get(setReport, "schema") != "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1" ||
                Get(setReport, "qualification") != "DiagnosticOnly" || Get(setReport, "admission") != "NotAdmitted" ||
                Get(setReport, "runId") != runId || Get(setReport, "runManifestSha256") != manifestSha ||
                Get(setReport, "cscInputCaptureSha256") != Get(cscPin, "sha256") ||
                Get(setReport, "roleReportSha256") != roleSha)
                throw new InvalidDataException("Role-set report is not joined to the exact run and PE-role report.");
            if (setReport.TryGetProperty("refusedCount", out JsonElement refusedCount) &&
                (!refusedCount.TryGetInt32(out int refusedRows) || refusedRows != 0) ||
                setReport.TryGetProperty("status", out JsonElement setStatus) &&
                setStatus.ValueKind == JsonValueKind.String && setStatus.GetString() == "Refused")
                throw new InvalidDataException("Role-set report is Refused or contains refused classifications.");

            string cscSha = Get(cscPin, "sha256");

            byte[] closureBytes = Read(closurePath);
            Pin(closureBytes, closureSha, "Runtime closure SHA mismatch.");
            using JsonDocument closureDoc = Strict(closureBytes);
            JsonElement closure = closureDoc.RootElement;
            if (Get(closure, "schema") != "circuitweave.csharp-hls-runtime-binding-closure-diagnostic/v1" ||
                Get(closure, "qualification") != "DiagnosticOnly" || Get(closure, "admission") != "NotAdmitted" ||
                Get(closure, "runId") != runId || Get(closure, "runManifestSha256") != manifestSha ||
                Get(closure, "cscInputCaptureSha256") != cscSha || Get(closure, "targetInventorySha256") != inventorySha ||
                Get(closure, "roleReportSha256") != roleSha)
                throw new InvalidDataException("Runtime closure is not joined to the exact run, capture, target inventory and role report.");

            JsonElement peRows = roleReport.GetProperty("rows");
            JsonElement roleRows = setReport.GetProperty("rows");
            JsonElement roots = closure.GetProperty("analyzerRoots");
            JsonElement loaded = closure.GetProperty("loadedImages");
            JsonElement edges = closure.GetProperty("edges");
            if (peRows.ValueKind != JsonValueKind.Array || roleRows.ValueKind != JsonValueKind.Array ||
                roots.ValueKind != JsonValueKind.Array || loaded.ValueKind != JsonValueKind.Array || edges.ValueKind != JsonValueKind.Array ||
                peRows.GetArrayLength() != cscRows.GetArrayLength() || roleRows.GetArrayLength() != cscRows.GetArrayLength() ||
                roots.GetArrayLength() != cscRows.GetArrayLength() || inventory.GetProperty("analyzers").GetArrayLength() != cscRows.GetArrayLength())
                throw new InvalidDataException("Runtime closure, role-set and exact-root row sets do not agree.");

            List<object> links = [];
            int inferred = 0, refused = 0;
            for (int t = 0; t < roots.GetArrayLength(); t++)
            {
                JsonElement target = roots[t], targetPe = peRows[t], targetRole = roleRows[t];
                JsonElement cscRoot = cscRows[t], inventoryRoot = inventory.GetProperty("analyzers")[t];
                if (Get(cscRoot, "Path") != Get(target, "cscPath") || Int(cscRoot, "bytes") != Int(target, "byteLength") ||
                    Get(cscRoot, "Sha256") != Get(target, "sha256") || Int(target, "ordinal") != t ||
                    Int(inventoryRoot, "ordinal") != t || Int(inventoryRoot, "byteLength") != Int(target, "byteLength") ||
                    Get(inventoryRoot, "sha256") != Get(target, "sha256") || Int(targetPe, "ordinal") != t ||
                    Get(target, "sha256") != Get(targetPe, "sha256") || Get(target, "byteLength") != Get(targetPe, "byteLength") ||
                    Get(target, "sha256") != Get(targetRole, "Sha256") || Get(target, "cscPath") != Get(targetPe, "cscPath") ||
                    Get(target, "cscPath") != Get(targetRole, "Path") ||
                    Get(targetPe, "roleQualification") != "DiagnosticOnly" || Get(targetPe, "roleAdmission") != "NotAdmitted")
                    throw new InvalidDataException("Runtime analyzer root is not byte-joined to the role evidence.");
                JsonElement[] inventoryMatches = inventory.GetProperty("analyzers").EnumerateArray().Where(row =>
                    Int(row, "byteLength") == Int(target, "byteLength") && Get(row, "sha256") == Get(target, "sha256")).ToArray();
                if (inventoryMatches.Length != 1)
                    throw new InvalidDataException("Csc analyzer root does not match exactly one target inventory image.");
                string[] targetRoles = Strings(targetRole.GetProperty("Roles"));
                JsonElement unresolvedEdges = targetRole.GetProperty("UnresolvedEdges");
                bool ancestryScanComplete = unresolvedEdges.ValueKind == JsonValueKind.Array &&
                    unresolvedEdges.GetArrayLength() == 0 && !Bool(targetRole, "UnresolvedEdgesTruncated") &&
                    Int(targetRole, "DecodedGenericTypeSpecificationCount") >= 0;
                bool targetEligible = Get(targetPe, "independentPeRole") == "Unknown" &&
                    Get(targetRole, "Classification") == "Unknown" && targetRoles.Length == 0 && ancestryScanComplete &&
                    Get(targetRole, "Reason") == "NoRecognizedRoslynRole" && Int(target, "loadedRootMatches") == 1 &&
                    Bool(target, "exactTargetInventoryJoin");

                List<object> candidates = [];
                if (targetEligible)
                {
                    for (int r = 0; r < roots.GetArrayLength(); r++)
                    {
                        if (r == t) continue;
                        JsonElement requester = roots[r], requesterPe = peRows[r], requesterRole = roleRows[r];
                        if (Int(requester, "ordinal") != r || Int(requesterPe, "ordinal") != r ||
                            Get(requester, "sha256") != Get(requesterPe, "sha256") ||
                            Get(requester, "byteLength") != Get(requesterPe, "byteLength") || Get(requester, "sha256") != Get(requesterRole, "Sha256") ||
                            Get(requester, "cscPath") != Get(requesterPe, "cscPath") || Get(requester, "cscPath") != Get(requesterRole, "Path"))
                            throw new InvalidDataException("Runtime requester root is not byte-joined to role evidence.");
                        string[] requesterRoles = Strings(requesterRole.GetProperty("Roles"));
                        if (!requesterRoles.Contains("SourceGenerator", StringComparer.Ordinal) ||
                            Get(requesterRole, "Classification") == "Unknown" || Get(requesterRole, "Classification") == "Refused") continue;

                        string requesterIdentity = Get(requester, "identity");
                        JsonElement[] requesterImages = loaded.EnumerateArray().Where(img =>
                            Norm(Get(img, "identity")) == Norm(requesterIdentity) &&
                            Get(img, "sha256") == Get(requester, "sha256") && Get(img, "byteLength") == Get(requester, "byteLength") &&
                            Bool(img, "byteHashVerified") && Bool(img, "metadataIdentityVerified")).ToArray();
                        if (requesterImages.Length != 1) continue;

                        foreach (JsonElement edge in edges.EnumerateArray())
                        {
                            if (Norm(Get(edge, "RequesterIdentity")) != Norm(requesterIdentity) ||
                                Int(edge, "SuccessfulEventCount") < 1 || !Bool(edge, "RequesterContextMatched") ||
                                Get(edge, "ResolvedSha256") != Get(target, "sha256") || Get(edge, "ResolvedByteLength") != Get(target, "byteLength")) continue;
                            string resolvedIdentity = Get(edge, "ResolvedImageIdentity");
                            JsonElement[] targetImages = loaded.EnumerateArray().Where(img =>
                                Norm(Get(img, "identity")) == Norm(resolvedIdentity) &&
                                Get(img, "sha256") == Get(target, "sha256") && Get(img, "byteLength") == Get(target, "byteLength") &&
                                Bool(img, "byteHashVerified") && Bool(img, "metadataIdentityVerified")).ToArray();
                            if (targetImages.Length == 1)
                                candidates.Add(new { requesterOrdinal = r, requesterSha256 = Get(requester, "sha256"), requesterIdentity,
                                    targetOrdinal = t, targetSha256 = Get(target, "sha256"), targetIdentity = resolvedIdentity,
                                    successfulEventCount = Get(edge, "SuccessfulEventCount"), requesterContextMatched = true,
                                    disposition = "GeneratorSupportDependency", admission = "NotAdmitted" });
                        }
                    }
                }
                if (!targetEligible || candidates.Count != 1) refused++;
                else inferred++;
                links.Add(new { targetOrdinal = t, targetSha256 = Get(target, "sha256"), peRole = Get(targetPe, "independentPeRole"),
                    targetRoleScan = Get(targetRole, "Classification"), disposition = !targetEligible ? "TargetRoleScanNotEligible" :
                        candidates.Count == 1 ? "GeneratorSupportDependency" : candidates.Count == 0 ? "NoExactGeneratorBinding" : "AmbiguousGeneratorBinding",
                    bindingCount = candidates.Count, bindings = candidates });
            }

            int roleSetComplete = 0, roleSetIncomplete = 0, roleSetAmbiguous = 0, roleSetUnknown = 0;
            object[] roleSetRows = new object[roleRows.GetArrayLength()];
            for (int i = 0; i < roleRows.GetArrayLength(); i++)
            {
                JsonElement set = roleRows[i];
                if (Get(set, "Schema") != "circuitweave.csharp-hls-analyzer-pe-role-set-classification/v2" ||
                    Get(set, "Qualification") != "DiagnosticOnly" || Get(set, "Admission") != "NotAdmitted")
                    throw new InvalidDataException("Role-set row schema, qualification or admission is unsupported.");
                string classification = Get(set, "Classification");
                if (classification is not ("Complete" or "Partial" or "Unknown" or "Refused"))
                    throw new InvalidDataException("Unsupported role-set classification.");
                string[] names = Strings(set.GetProperty("Roles"));
                if (names.Length > 8 || names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                    names.Any(name => name is not ("DiagnosticAnalyzer" or "SourceGenerator")))
                    throw new InvalidDataException("Role-set role list is malformed or unsupported.");
                if (Get(set, "Path") != Get(peRows[i], "cscPath") || Get(set, "Sha256") != Get(peRows[i], "sha256"))
                    throw new InvalidDataException("Role-set row does not match ordered Csc bytes.");
                bool complete = classification == "Complete" && names.Length == 1;
                if (complete) roleSetComplete++; else roleSetIncomplete++;
                if (names.Length > 1) roleSetAmbiguous++;
                if (names.Length == 0 || classification is "Unknown" or "Refused") roleSetUnknown++;
                roleSetRows[i] = new { ordinal = i, cscPath = Get(peRows[i], "cscPath"), byteLength = Int(peRows[i], "byteLength"),
                    sha256 = Get(peRows[i], "sha256"), roles = names, effectiveRole = names.Length == 1 ? names[0] : "Unknown",
                    classification, reason = Get(set, "Reason"), roleComplete = complete };
            }
            bool roleCompleteOverall = roleSetComplete == roleRows.GetArrayLength() && roleSetIncomplete == 0 &&
                roleSetAmbiguous == 0 && roleSetUnknown == 0;
            var roleSetCrosswalk = new { schema = "circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v2",
                qualification = "DiagnosticOnly", admission = "NotAdmitted",
                status = roleCompleteOverall ? "CompleteDiagnosticCrosswalkV2" : "Incomplete", runId,
                runManifestSha256 = manifestSha, cscInputCaptureSha256 = cscSha, targetInventorySha256 = inventorySha,
                peRoleEvidenceReportSha256 = roleSha, roleSetReportSha256 = setSha,
                cscAnalyzerRootCount = cscRows.GetArrayLength(), roleSetCompleteRootCount = roleSetComplete,
                roleSetIncompleteRootCount = roleSetIncomplete, roleSetAmbiguousRootCount = roleSetAmbiguous,
                roleSetUnknownRootCount = roleSetUnknown, roleSetRows };
            var report = new { schema = Schema, qualification = "DiagnosticOnly", admission = "NotAdmitted",
                status = "DiagnosticOnly", runId, runManifestSha256 = manifestSha, runtimeClosureSha256 = closureSha,
                runtimeClosureStatus = Get(closure, "status"), sdkClosureComplete = false, dependencyClosure = "NotEstablished",
                inferredGeneratorSupportDependencyCount = inferred, refusedOrUnresolvedTargetCount = refused,
                rawPeRolesPreserved = true, roleSetCrosswalkSha256 = setSha, supportDependencyRows = links,
                roleSetCrosswalk };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
            WriteNew(outputPath, output);
            Console.WriteLine($"DiagnosticOnly support dependency crosswalk run={runId} inferred={inferred} unresolved={refused} admission=NotAdmitted output={outputPath} bytes={output.Length} sha256={Sha(output)}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or JsonException or FormatException or
            UnauthorizedAccessException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", admission = "NotAdmitted", message = ex.Message.Length <= 512 ? ex.Message : ex.Message[..512] }));
            return 2;
        }
    }

    private static string Existing(string p) => Path.IsPathFullyQualified(p) && File.Exists(p) ? Path.GetFullPath(p) : throw new ArgumentException("Input must be an existing absolute file.");
    private static string ManifestChild(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) ||
            relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(x => x is "." or ".."))
            throw new InvalidDataException("Manifest child path is unsafe.");
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!child.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Manifest child escaped its run root.");
        return child;
    }
    private static void VerifyManifestArtifact(byte[] bytes, JsonElement pin, string label)
    {
        if (Sha(bytes) != ShaArg(Get(pin, "sha256")) ||
            pin.TryGetProperty("bytes", out JsonElement size) && (!size.TryGetInt64(out long n) || n != bytes.Length))
            throw new InvalidDataException(label + " does not match manifest pins.");
    }
    private static string NewOutput(string p) { if (!Path.IsPathFullyQualified(p)) throw new ArgumentException("Output must be absolute."); string f = Path.GetFullPath(p); if (File.Exists(f) || Directory.Exists(f)) throw new IOException("Output already exists."); return f; }
    private static byte[] Read(string p) { FileInfo i = new(p); if (!i.Exists || i.Length < 1 || i.Length > MaxBytes || (i.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Input is missing, a reparse point, or outside byte bound."); byte[] b = File.ReadAllBytes(p); if (b.LongLength != i.Length) throw new InvalidDataException("Input changed while being read."); return b; }
    private static JsonDocument Strict(byte[] b) { JsonDocument d = JsonDocument.Parse(b, new JsonDocumentOptions { MaxDepth = 48 }); if (Duplicates(d.RootElement)) { d.Dispose(); throw new InvalidDataException("Input JSON has duplicate properties."); } return d; }
    private static bool Duplicates(JsonElement e) { if (e.ValueKind == JsonValueKind.Object) { HashSet<string> n = new(StringComparer.Ordinal); foreach (JsonProperty p in e.EnumerateObject()) if (!n.Add(p.Name) || Duplicates(p.Value)) return true; } else if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement x in e.EnumerateArray()) if (Duplicates(x)) return true; return false; }
    private static string Get(JsonElement e, string n) => Get(e.GetProperty(n));
    private static int Int(JsonElement e, string n) => e.GetProperty(n).TryGetInt32(out int value) ? value : throw new InvalidDataException("Malformed integer field.");
    private static bool Bool(JsonElement e, string n) => e.GetProperty(n).ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => throw new InvalidDataException("Malformed boolean field.") };
    private static string Get(JsonElement e) => e.ValueKind switch { JsonValueKind.String => e.GetString()!, JsonValueKind.Number => e.GetRawText(), JsonValueKind.True => "true", JsonValueKind.False => "false", _ => throw new InvalidDataException("Missing or malformed required field.") };
    private static string[] Strings(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : throw new InvalidDataException("Role must be string.")).ToArray() : throw new InvalidDataException("Roles must be an array.");
    private static string Norm(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant();
    private static string ShaArg(string s) => s.Length == 64 && s.All(char.IsAsciiHexDigit) ? s.ToLowerInvariant() : throw new ArgumentException("SHA-256 must contain 64 hex digits.");
    private static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexStringLower(SHA256.HashData(b));
    private static void Pin(byte[] b, string s, string error) { if (Sha(b) != s) throw new InvalidDataException(error); }
    private static void WriteNew(string path, byte[] bytes)
    {
        string parent = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (FileStream f = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { f.Write(bytes); f.Flush(true); }
            File.Move(staging, path);
        }
        finally { if (File.Exists(staging)) File.Delete(staging); }
    }
}
