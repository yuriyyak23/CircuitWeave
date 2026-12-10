using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

internal static class ExactRunV7RoleSetDiagnostic
{
    private const string RunId = "20261209T145501122Z-e50224d424e1444cab696eac84738658";
    private const string ManifestSha = "07612ae78490e988dd138277bf0874679a8c18f9e11c05673aa3f3c41127e4fa";
    private const string CscInputsSha = "131fed0fbf0b573116219158cd065a330b7fa376de951a0e39c4b099eb693937";
    private const string RoleReportSha = "e2940505ba7a9a93f06b98803ee8b51e86dafb660eee49490d44cdaabbe2922b";
    private const string ClosureReportSha = "197e851a7343931ee2353de05a3a4844612dfaaaef58556170eb8f4541b2728b";
    private const string CurrentRunId = "20261209T163336031Z-a4311cf255964b2daf7ecf5508ccbc13";
    private const string CurrentManifestSha = "425c07fd84c138fdbe3655f9ae77c14f63f7af70c9cbfec3f4f0b167cb5da2cb";
    private const string CurrentCscInputsSha = "d6709b347b5552f4651a4904eb2c696c11859eef3d01c0b66411fa928ba09c56";
    private const string CurrentRoleReportSha = "41c2834e5189e24eae16de16021c219463c6bb998f1a6d9d3b4f082dcae96d2a";
    private const string CurrentClosureReportSha = "abe248bbbef487174f11d943cf28e66d2e35cbcd44a37b98cd817a2387ba44eb";
    private const string CurrentTargetInventorySha = "5985fc94b37c2a57da1e416981e008a4c3ee016e6b73f3e47019ef610810a4de";

    public static void Run(string runDirectory, string roleReportPath, string closureReportPath)
        => RunPinned(runDirectory, roleReportPath, closureReportPath, RunId, ManifestSha, CscInputsSha,
            RoleReportSha, ClosureReportSha, "253a35577db6a7f34d782eee603309ef6ab213bda4a258a6592ae0c12059d134");

    public static void RunCurrent(string runDirectory, string roleReportPath, string closureReportPath, string targetInventoryPath)
        => RunPinned(runDirectory, roleReportPath, closureReportPath, CurrentRunId, CurrentManifestSha, CurrentCscInputsSha,
            CurrentRoleReportSha, CurrentClosureReportSha, CurrentTargetInventorySha, targetInventoryPath);

    public static void RunExternal(string runDirectory, string manifestSha, string targetInventoryPath, string targetInventorySha,
        string roleReportPath, string roleReportSha, string closureReportPath, string closureReportSha, string outputPath)
    {
        // The Csc capture pin is intentionally read from the externally pinned manifest, so all
        // secondary reports must agree with the exact run manifest selected by the caller.
        byte[] manifestBytes = ReadPinned(Path.Combine(runDirectory, "run-manifest.json"), manifestSha, 2 * 1024 * 1024);
        using JsonDocument document = JsonDocument.Parse(manifestBytes);
        JsonElement manifest = document.RootElement;
        string runId = Text(manifest, "runId");
        string cscInputsSha = Text(manifest.GetProperty("cscInputs"), "sha256");
        RunPinned(runDirectory, roleReportPath, closureReportPath, runId, manifestSha, cscInputsSha,
            roleReportSha, closureReportSha, targetInventorySha, targetInventoryPath, outputPath);
    }

    private static void RunPinned(string runDirectory, string roleReportPath, string closureReportPath,
        string runId, string manifestSha, string cscInputsSha, string roleReportSha, string closureReportSha,
        string targetInventorySha, string? targetInventoryPath = null, string? explicitOutputPath = null)
    {
        Require(Path.GetFileName(runDirectory) == runId, "Only the exact pinned fresh v7 run is enabled.");
        byte[] manifestBytes = ReadPinned(Path.Combine(runDirectory, "run-manifest.json"), manifestSha, 2 * 1024 * 1024);
        byte[] cscBytes = ReadPinned(Path.Combine(runDirectory, "csc-inputs", "csc-input-capture.json"), cscInputsSha, 4 * 1024 * 1024);
        byte[] roleBytes = ReadPinned(roleReportPath, roleReportSha, 4 * 1024 * 1024);
        byte[] closureBytes = ReadPinned(closureReportPath, closureReportSha, 8 * 1024 * 1024);
        using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
        using JsonDocument cscDoc = JsonDocument.Parse(cscBytes);
        using JsonDocument roleDoc = JsonDocument.Parse(roleBytes);
        using JsonDocument closureDoc = JsonDocument.Parse(closureBytes);
        JsonElement manifest = manifestDoc.RootElement;
        JsonElement role = roleDoc.RootElement;
        JsonElement closureRoot = closureDoc.RootElement;
        Require(Text(manifest, "runId") == runId && Text(manifest, "schema") == "circuitweave.8080-captured-run/v7",
            "Pinned manifest identity/schema mismatch.");
        Require(Text(role, "runId") == runId && Text(role, "runManifestSha256") == manifestSha &&
            Text(role, "cscInputCaptureSha256") == cscInputsSha && Text(role, "targetResolvedAnalyzerInventorySha256") == targetInventorySha,
            "Role report is not bound to the exact run and final-item inventory.");
        Require(Text(closureRoot, "runId") == runId && Text(closureRoot, "runManifestSha256") == manifestSha &&
            Text(closureRoot, "cscInputCaptureSha256") == cscInputsSha && Text(closureRoot, "roleReportSha256") == roleReportSha &&
            Text(closureRoot, "targetInventorySha256") == Text(role, "targetResolvedAnalyzerInventorySha256") &&
            !closureRoot.GetProperty("closureComplete").GetBoolean() && !closureRoot.GetProperty("sdkClosureComplete").GetBoolean(),
            "Runtime closure pins or diagnostic scope changed.");

        if (targetInventoryPath is not null)
        {
            byte[] targetBytes = ReadPinned(targetInventoryPath, targetInventorySha, 8 * 1024 * 1024);
            using JsonDocument targetDoc = JsonDocument.Parse(targetBytes);
            JsonElement target = targetDoc.RootElement;
            JsonElement cscAnalyzers = cscDoc.RootElement.GetProperty("analyzers");
            JsonElement targetAnalyzers = target.GetProperty("analyzers");
            Require(Text(target, "schema") == "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1" &&
                Text(target, "qualification") == "DiagnosticOnly" && Text(target, "admission") == "NotAdmitted" &&
                Text(target, "runId") == runId && Text(target, "runManifestSha256") == manifestSha &&
                Text(target, "projectCaptureSha256") == Text(manifest.GetProperty("sdkProjectCapture"), "sha256") &&
                Text(target, "projectAssetsSha256") == Text(manifest.GetProperty("projectAssets"), "sha256") &&
                target.GetProperty("projectAssetsUnchanged").GetBoolean() &&
                !target.GetProperty("restoreRequested").GetBoolean() &&
                !target.GetProperty("coreCompileRequested").GetBoolean() &&
                !target.GetProperty("cscRequested").GetBoolean() &&
                targetAnalyzers.GetArrayLength() == 10 && cscAnalyzers.GetArrayLength() == 10,
                "Exact target inventory pins or diagnostic-only boundaries changed.");
            foreach (JsonElement cscInputRow in cscAnalyzers.EnumerateArray())
            {
                long length = GetNumber(cscInputRow, "bytes");
                string sha = Text(cscInputRow, "Sha256");
                Require(targetAnalyzers.EnumerateArray().Count(targetRoot =>
                        GetNumber(targetRoot, "byteLength") == length && Text(targetRoot, "sha256") == sha) == 1,
                    "A captured Csc analyzer root does not match exactly one final target Analyzer item by length/SHA.");
            }
        }

        string bundleManifestPath = Path.Combine(runDirectory, "csc-runtime-image-bundle", "manifest.json");
        JsonElement bundlePin = manifest.GetProperty("cscRuntimeImageBundle");
        byte[] bundleBytes = ReadPinned(bundleManifestPath, Text(bundlePin, "sha256"), 2 * 1024 * 1024);
        using JsonDocument bundleDoc = JsonDocument.Parse(bundleBytes);
        JsonElement bundle = bundleDoc.RootElement;
        JsonElement bundleRows = bundle.GetProperty("images");
        JsonElement closureImageRows = closureRoot.GetProperty("loadedImages");
        Require(bundleRows.GetArrayLength() is > 0 and <= 256 && closureImageRows.GetArrayLength() is > 0 and <= 256 &&
            closureRoot.GetProperty("rehashedLoadedImageCount").GetInt32() == closureImageRows.GetArrayLength(),
            "Runtime image bundle/closure counts are invalid or exceed diagnostic bounds.");
        var imageByPath = new Dictionary<string, CSharpHlsAnalyzerPeClosureImage>(StringComparer.Ordinal);
        foreach (JsonElement joined in closureImageRows.EnumerateArray())
        {
            string rehashedPath = Text(joined, "rehashedPath");
            const string bundlePrefix = "csc-runtime-image-bundle/";
            Require(rehashedPath.StartsWith(bundlePrefix, StringComparison.Ordinal), "Closure image is outside the retained runtime bundle.");
            string relative = SafeRelative(rehashedPath[bundlePrefix.Length..]);
            JsonElement[] matchingBundleRows = bundleRows.EnumerateArray().Where(row => Text(row, "relativePath") == relative).ToArray();
            Require(matchingBundleRows.Length == 1, "A retained closure image does not map to exactly one runtime bundle row.");
            JsonElement row = matchingBundleRows[0];
            string sha = Text(row, "sha256");
            int length = row.GetProperty("byteLength").GetInt32();
            Require(Text(joined, "sha256") == sha && joined.GetProperty("byteLength").GetInt32() == length &&
                Text(joined, "identity") == Text(row, "identity") && joined.GetProperty("byteHashVerified").GetBoolean() &&
                joined.GetProperty("metadataIdentityVerified").GetBoolean() && joined.GetProperty("failure").ValueKind == JsonValueKind.Null,
                "Runtime closure row does not match the pinned bundle image.");
            byte[] image = ReadPinned(Path.Combine(runDirectory, "csc-runtime-image-bundle", relative.Replace('/', Path.DirectorySeparatorChar)), sha,
                CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumImageBytes);
            Require(image.Length == length, "Runtime image byte length differs from its manifest row.");
            imageByPath.Add(relative, new(Text(row, "identity"), image, sha));
        }
        CSharpHlsAnalyzerPeClosureImage[] runtimeImages = imageByPath.Values.ToArray();

        JsonElement roleRows = role.GetProperty("rows");
        var aliases = new Dictionary<string, CSharpHlsAnalyzerPeReferenceAlias>(StringComparer.Ordinal);
        int observedAliasCount = 0;
        foreach (JsonElement row in roleRows.EnumerateArray())
        foreach (JsonElement edge in row.GetProperty("observedRoslynBindingEdges").EnumerateArray())
        {
            Require(Text(edge, "eventName") == "AssemblyLoadStop" && edge.GetProperty("success").GetBoolean() &&
                edge.GetProperty("eventId").GetInt32() == 291, "Role alias is not an exact successful event-291 observation.");
            AddAlias(aliases, new(291, true, Text(edge, "requestingAssembly"), Text(edge, "requestedIdentity"),
                Text(edge, "resultIdentity"), Text(edge, "resultPath"), edge.GetProperty("resultByteLength").GetInt64(),
                Text(edge, "resultSha256")), runtimeImages, closureImageRows);
            observedAliasCount++;
        }

        JsonElement analyzerRows = cscDoc.RootElement.GetProperty("analyzers");
        Require(analyzerRows.GetArrayLength() == 10 && roleRows.GetArrayLength() == 10, "Expected ten exact Csc roots and role rows.");
        string cscRoot = Path.Combine(runDirectory, "csc-inputs");
        var roots = new List<(string Path, byte[] Bytes, string Sha)>();
        foreach (JsonElement row in analyzerRows.EnumerateArray())
        {
            string relative = SafeRelative(Text(row, "Path"));
            string sha = Text(row, "Sha256");
            byte[] image = ReadPinned(Path.Combine(cscRoot, relative.Replace('/', Path.DirectorySeparatorChar)), sha,
                CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumImageBytes);
            Require(image.LongLength == row.GetProperty("bytes").GetInt64(), "Csc root byte length differs from its pinned capture row.");
            roots.Add((relative, image, sha));
        }

        CSharpHlsAnalyzerPeRoleSetClassificationV2[] firstPass = roots.Select(root =>
            CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(root.Path, root.Bytes, root.Sha, runtimeImages, aliases.Values.ToArray())).ToArray();
        var unresolvedPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CSharpHlsAnalyzerPeRoleSetClassificationV2 row in firstPass)
        foreach (CSharpHlsAnalyzerPeUnresolvedEdgeV2 edge in row.UnresolvedEdges)
        {
            const string prefix = "TypeReference:";
            if (edge.Reason != "MissingExactImage" || !edge.TargetMetadata.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string targetIdentity = edge.TargetMetadata[prefix.Length..].Split(':', 2)[0];
            unresolvedPairs.Add(IdentityKey(edge.SourceAssemblyIdentity) + "\0" + IdentityKey(targetIdentity));
        }

        int graphAliasCount = 0;
        foreach (JsonElement edge in closureRoot.GetProperty("edges").EnumerateArray())
        {
            if (edge.GetProperty("SuccessfulEventCount").GetInt32() <= 0 || !edge.GetProperty("RequesterContextMatched").GetBoolean()) continue;
            string pair = IdentityKey(Text(edge, "RequesterIdentity")) + "\0" + IdentityKey(Text(edge, "RequestedIdentity"));
            if (!unresolvedPairs.Contains(pair)) continue;
            string targetSha = Text(edge, "ResolvedSha256");
            long targetLength = edge.GetProperty("ResolvedByteLength").GetInt64();
            CSharpHlsAnalyzerPeClosureImage target = runtimeImages.Single(image => IdentityKey(image.Name) == IdentityKey(Text(edge, "ResolvedImageIdentity")) &&
                image.Bytes.Length == targetLength && image.Sha256 == targetSha);
            JsonElement targetRow = bundleRows.EnumerateArray().Single(image => Text(image, "identity") == target.Name &&
                Text(image, "sha256") == targetSha && image.GetProperty("byteLength").GetInt64() == targetLength);
            string resultPath = Text(targetRow, "observedPath");
            AddAlias(aliases, new(291, true, Text(edge, "RequesterIdentity"), Text(edge, "RequestedIdentity"),
                target.Name, resultPath, targetLength, targetSha), runtimeImages, closureImageRows);
            graphAliasCount++;
        }

        CSharpHlsAnalyzerPeRoleSetClassificationV2[] classifications = roots.Select(root =>
            CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(root.Path, root.Bytes, root.Sha, runtimeImages, aliases.Values.ToArray())).ToArray();
        byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1",
            qualification = "DiagnosticOnly", admission = "NotAdmitted", runId,
            runManifestSha256 = manifestSha, cscInputCaptureSha256 = cscInputsSha,
            targetInventorySha256 = targetInventorySha, roleReportSha256 = roleReportSha, runtimeBindingClosureSha256 = closureReportSha,
            closureComplete = false, sdkClosureComplete = false,
            runtimeImageBundleSha256 = Text(bundlePin, "sha256"), pinnedRuntimeImages = runtimeImages.Length,
            observedAliasCount, closureGraphAliasCount = graphAliasCount, unresolvedMissingAliasPairCount = unresolvedPairs.Count,
            rows = classifications,
            completeRoleCount = classifications.Count(row => row.Classification == "Complete"),
            partialRoleCount = classifications.Count(row => row.Classification == "Partial"),
            unknownRoleCount = classifications.Count(row => row.Classification == "Unknown"),
            refusedCount = classifications.Count(row => row.Classification == "Refused"),
            claimLimits = new[]
            {
                "Roles are derived from exact pinned PE metadata and Roslyn contract ancestry; filenames and inherited role labels are not used.",
                "Closure-graph aliases are added only for missing exact TypeReference image pairs from the first-pass PE walk and only when a successful context-matched binder edge joins exact image identity, bytes and SHA.",
                "Results remain DiagnosticOnly/NotAdmitted and do not establish generator callbacks, accepted zero-output, SDK closure, or request admission."
            }
        }, new JsonSerializerOptions { WriteIndented = true });
        string outputName = runId == CurrentRunId
            ? "analyzer-pe-role-set-v2-current-run-verified.json"
            : "analyzer-pe-role-set-v2-final-items.json";
        string outputPath = explicitOutputPath ?? Path.Combine(Path.GetDirectoryName(roleReportPath)!, outputName);
        outputPath = Path.GetFullPath(outputPath);
        if (File.Exists(outputPath)) throw new IOException("Role-set output already exists; refusing to overwrite pinned evidence.");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        string temporaryOutputPath = outputPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream output = new(temporaryOutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(reportBytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryOutputPath, outputPath);
        }
        finally
        {
            if (File.Exists(temporaryOutputPath)) File.Delete(temporaryOutputPath);
        }
        Console.WriteLine($"PASS exact-run v7 role-set diagnostic run={runId} roots={roots.Count} images={runtimeImages.Length} aliases={aliases.Count} complete={classifications.Count(row => row.Classification == "Complete")} partial={classifications.Count(row => row.Classification == "Partial")} unknown={classifications.Count(row => row.Classification == "Unknown")} refused={classifications.Count(row => row.Classification == "Refused")}");
        Console.WriteLine($"Report {outputPath} {reportBytes.Length} bytes SHA-256={Sha(reportBytes)}");
        foreach (CSharpHlsAnalyzerPeRoleSetClassificationV2 row in classifications)
            Console.WriteLine($"{row.Classification} roles=[{string.Join(',', row.Roles)}] reason={row.Reason} path={row.Path}");
    }

    private static void AddAlias(Dictionary<string, CSharpHlsAnalyzerPeReferenceAlias> aliases,
        CSharpHlsAnalyzerPeReferenceAlias alias, IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> images, JsonElement loadedImages)
    {
        Require(alias.EventId == 291 && alias.Success && Path.IsPathFullyQualified(alias.ResultPath), "Alias evidence is not a bounded successful event.");
        CSharpHlsAnalyzerPeClosureImage image = images.Single(row => IdentityKey(row.Name) == IdentityKey(alias.TargetAssemblyIdentity));
        JsonElement[] joined = loadedImages.EnumerateArray().Where(row => IdentityKey(Text(row, "identity")) == IdentityKey(alias.TargetAssemblyIdentity) &&
            Text(row, "observedPath").Equals(alias.ResultPath, StringComparison.OrdinalIgnoreCase) &&
            row.GetProperty("byteLength").GetInt64() == alias.ResultByteLength && Text(row, "sha256") == alias.TargetSha256 &&
            row.GetProperty("byteHashVerified").GetBoolean() && row.GetProperty("metadataIdentityVerified").GetBoolean() &&
            row.GetProperty("failure").ValueKind == JsonValueKind.Null).ToArray();
        Require(joined.Length == 1 && image.Bytes.Length == alias.ResultByteLength && image.Sha256 == alias.TargetSha256,
            "Alias result is not uniquely joined to the exact re-read runtime image.");
        string key = IdentityKey(alias.RequestingAssemblyIdentity) + "\0" + IdentityKey(alias.RequestedAssemblyIdentity);
        if (aliases.TryGetValue(key, out CSharpHlsAnalyzerPeReferenceAlias? prior))
            Require(IdentityKey(prior.TargetAssemblyIdentity) == IdentityKey(alias.TargetAssemblyIdentity) && prior.TargetSha256 == alias.TargetSha256,
                "Conflicting observed aliases for the same requester/request pair.");
        else aliases.Add(key, alias);
    }

    private static string SafeRelative(string value)
    {
        Require(!Path.IsPathRooted(value) && !value.Contains('\\') &&
            !value.Split('/').Any(part => part.Length == 0 || part is "." or ".."), "Unsafe relative artifact path.");
        return value;
    }
    private static byte[] ReadPinned(string path, string expectedSha, int maximumBytes)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(stream.Length is > 0 && stream.Length <= maximumBytes, "Pinned artifact exceeds its byte bound.");
        using MemoryStream output = new(checked((int)stream.Length));
        stream.CopyTo(output);
        byte[] bytes = output.ToArray();
        Require(stream.Length == bytes.LongLength && Sha(bytes) == expectedSha, "Pinned artifact length or SHA-256 mismatch.");
        return bytes;
    }
    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).ValueKind == JsonValueKind.String && element.GetProperty(property).GetString() is { } value
            ? value : throw new InvalidDataException("Invalid text property " + property);
    private static long GetNumber(JsonElement element, string property) =>
        element.GetProperty(property).TryGetInt64(out long value) ? value : throw new InvalidDataException("Invalid number property " + property);
    private static string IdentityKey(string value) => string.Join(',', value.Split(',').Select(part => part.Trim()));
    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
}
