using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

/// <summary>
/// Diagnostic-only Microsoft.Build import observer. It is intentionally not wired
/// into production capture or SDK-closure admission.
/// </summary>
internal static class MsBuildImportObservationProbe
{
    private const int MaxImports = 512;
    private const int MaxEvaluatedItems = 8192;
    private const int MaxSelectedMetadata = 16;
    private const int MaxGlobalProperties = 128;
    private const int MaxGlobalPropertiesBytes = 64 * 1024;
    private const long MaxInputBytes = 8 * 1024 * 1024;
    private const long MaxTotalInputBytes = 64 * 1024 * 1024;
    private const int MaxOutputBytes = 4 * 1024 * 1024;

    internal static int Run(string[] args)
    {
        if (args.Length is not (4 or 6)) return 64;
        if (!OperatingSystem.IsWindows()) return 69;
        using IDisposable pathBoundary = CircuitWeave.Frontend.Roslyn.Bridge.AppContainerPathBoundaryV1.BeginCaptureScope();
        string projectPath = Path.GetFullPath(args[0]);
        string stagedSdkRoot = Path.GetFullPath(args[1]);
        string sdkVersion = args[2];
        string outputPath = Path.GetFullPath(args[3]);
        string? globalPropertiesPath = args.Length == 6 ? Path.GetFullPath(args[4]) : null;
        string? requestPath = args.Length == 6 ? Path.GetFullPath(args[5]) : null;
        string sandboxRoot = Environment.GetEnvironmentVariable("CW_APP_CONTAINER_SANDBOX_ROOT") ??
            throw new InvalidDataException("The host-issued AppContainer sandbox root is missing.");
        sandboxRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sandboxRoot));
        EnsureInsideSandbox(sandboxRoot, projectPath);
        EnsureInsideSandbox(sandboxRoot, stagedSdkRoot);
        EnsureInsideSandbox(sandboxRoot, outputPath);
        EnsureOrdinaryPath(sandboxRoot, projectPath, mustExist: true);
        EnsureOrdinaryPath(sandboxRoot, stagedSdkRoot, mustExist: true);
        EnsureOrdinaryPath(sandboxRoot, outputPath, mustExist: false);
        if (File.Exists(outputPath)) throw new InvalidDataException("Observer output already exists.");
        if (globalPropertiesPath is not null)
        {
            EnsureInsideSandbox(sandboxRoot, globalPropertiesPath);
            EnsureOrdinaryPath(sandboxRoot, globalPropertiesPath, mustExist: true);
            EnsureInsideSandbox(sandboxRoot, requestPath!);
            EnsureOrdinaryPath(sandboxRoot, requestPath!, mustExist: true);
        }

        string sdkDirectory = Path.Combine(stagedSdkRoot, "sdk", sdkVersion);
        EnsureInsideSandbox(sandboxRoot, sdkDirectory);
        EnsureOrdinaryPath(sandboxRoot, sdkDirectory, mustExist: true);
        string buildPath = Path.Combine(sdkDirectory, "Microsoft.Build.dll");
        string frameworkPath = Path.Combine(sdkDirectory, "Microsoft.Build.Framework.dll");
        foreach (string path in new[] { buildPath, frameworkPath })
        {
            EnsureInsideSandbox(sandboxRoot, path);
            EnsureOrdinaryPath(sandboxRoot, path, mustExist: true);
        }

        byte[] projectBytes = ReadBounded(projectPath, MaxInputBytes);
        byte[] buildBytes = ReadBounded(buildPath, MaxInputBytes);
        byte[] frameworkBytes = ReadBounded(frameworkPath, MaxInputBytes);
        long totalInputBytes = checked(projectBytes.LongLength + buildBytes.LongLength + frameworkBytes.LongLength);
        Dictionary<string, string> globalProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? observationRequestSha256 = null;
        string? sourceTreeSha256 = null;
        string? packageInputSha256 = null;
        string? sdkManifestSha256 = null;
        string? projectAssetsSha256 = null;
        string? buildRequestSha256 = null;
        string? runId = null;
        List<object> generatedInputRows = new List<object>();
        if (globalPropertiesPath is not null)
        {
            byte[] globalsBytes = ReadBounded(globalPropertiesPath, MaxGlobalPropertiesBytes);
            byte[] requestBytes = ReadBounded(requestPath!, 128 * 1024);
            observationRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(requestBytes));
            using JsonDocument globalsDocument = JsonDocument.Parse(globalsBytes);
            JsonElement globalsRoot = globalsDocument.RootElement;
            if (globalsRoot.GetProperty("schema").GetString() != "circuitweave.msbuild-root-global-properties/v1")
                throw new InvalidDataException("Unsupported root-global-properties document.");
            JsonElement properties = globalsRoot.GetProperty("properties");
            if (properties.ValueKind != JsonValueKind.Array || properties.GetArrayLength() > MaxGlobalProperties)
                throw new InvalidDataException("Root-global-properties count exceeded the probe bound.");
            string? lastName = null;
            foreach (JsonElement pair in properties.EnumerateArray())
            {
                string name = pair.GetProperty("name").GetString() ?? string.Empty;
                string value = pair.GetProperty("value").GetString() ?? string.Empty;
                if (name.Length is < 1 or > 256 || value.Length > 8192 ||
                    (lastName is not null && StringComparer.OrdinalIgnoreCase.Compare(lastName, name) >= 0) ||
                    !globalProperties.TryAdd(name, value))
                    throw new InvalidDataException("Root-global-properties are malformed, duplicated or unsorted.");
                lastName = name;
            }
            using JsonDocument requestDocument = JsonDocument.Parse(requestBytes);
            JsonElement request = requestDocument.RootElement;
            if (request.GetProperty("schema").GetString() != "circuitweave.8080-msbuild-import-observation-request/v1" ||
                request.GetProperty("globalPropertiesSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(globalsBytes)) ||
                request.GetProperty("projectSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(projectBytes)) ||
                request.GetProperty("sdkVersion").GetString() != sdkVersion)
                throw new InvalidDataException("Observation request does not bind the exact project, SDK version and globals bytes.");
            sourceTreeSha256 = request.GetProperty("sourceTreeSha256").GetString();
            runId = request.GetProperty("runId").GetString();
            packageInputSha256 = request.GetProperty("packageInputSha256").GetString();
            sdkManifestSha256 = request.GetProperty("sdkManifestSha256").GetString();
            projectAssetsSha256 = request.GetProperty("projectAssetsSha256").GetString();
            buildRequestSha256 = request.GetProperty("buildRequestSha256").GetString();
            if (new[] { sourceTreeSha256, packageInputSha256, sdkManifestSha256, projectAssetsSha256, buildRequestSha256 }
                .Any(value => value is null || value.Length != 64 || value.Any(c => !Uri.IsHexDigit(c))))
                throw new InvalidDataException("Observation request contains an invalid evidence digest.");
            JsonElement requestProperties = request.GetProperty("globalProperties");
            if (requestProperties.ValueKind != JsonValueKind.Array || requestProperties.GetArrayLength() != globalProperties.Count)
                throw new InvalidDataException("Observation request global-property rows differ from the separately pinned globals document.");
            int globalIndex = 0;
            foreach (JsonElement pair in requestProperties.EnumerateArray())
            {
                KeyValuePair<string, string> expected = globalProperties.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase).ElementAt(globalIndex++);
                if (pair.GetProperty("name").GetString() != expected.Key || pair.GetProperty("value").GetString() != expected.Value)
                    throw new InvalidDataException("Observation request global-property rows do not match the sorted global document.");
            }
            string assetsPath = ResolveRelativePath(sandboxRoot, request.GetProperty("projectAssetsRelativePath").GetString());
            byte[] assetsBytes = ReadBounded(assetsPath, MaxInputBytes);
            if (Convert.ToHexStringLower(SHA256.HashData(assetsBytes)) != projectAssetsSha256)
                throw new InvalidDataException("project.assets.json changed after the observation request was prepared.");
            totalInputBytes = checked(totalInputBytes + globalsBytes.LongLength + requestBytes.LongLength + assetsBytes.LongLength);
            JsonElement generatedFiles = request.GetProperty("generatedNuGetFiles");
            if (generatedFiles.ValueKind != JsonValueKind.Array || generatedFiles.GetArrayLength() != 2)
                throw new InvalidDataException("Expected exactly the generated NuGet props and targets input rows.");
            foreach (JsonElement file in generatedFiles.EnumerateArray())
            {
                string relative = file.GetProperty("relativePath").GetString() ?? string.Empty;
                string generatedPath = ResolveRelativePath(sandboxRoot, relative);
                byte[] bytes = ReadBounded(generatedPath, MaxInputBytes);
                string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (bytes.LongLength != file.GetProperty("bytes").GetInt64() || sha256 != file.GetProperty("sha256").GetString())
                    throw new InvalidDataException("Generated NuGet props/targets changed before ProjectCollection evaluation.");
                generatedInputRows.Add(new { relativePath = relative, bytes = bytes.LongLength, sha256 });
                totalInputBytes = checked(totalInputBytes + bytes.LongLength);
            }
            if (totalInputBytes > MaxTotalInputBytes)
                throw new InvalidDataException("Observation request inputs exceeded the total input byte bound.");
        }
        Environment.SetEnvironmentVariable("MSBuildSDKsPath", Path.Combine(sdkDirectory, "Sdks"));
        Environment.SetEnvironmentVariable("MSBuildExtensionsPath", sdkDirectory);
        Environment.SetEnvironmentVariable("MSBUILD_EXE_PATH", Path.Combine(sdkDirectory, "MSBuild.dll"));
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string candidate = Path.Combine(sdkDirectory, name.Name + ".dll");
            return File.Exists(candidate) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate) : null;
        };

        Assembly framework = AssemblyLoadContext.Default.LoadFromAssemblyPath(frameworkPath);
        Assembly build = AssemblyLoadContext.Default.LoadFromAssemblyPath(buildPath);
        Version? frameworkVersion = framework.GetName().Version;
        Version? buildVersion = build.GetName().Version;
        if (frameworkVersion is null || buildVersion is null)
            throw new InvalidDataException("Pinned MSBuild assemblies did not expose assembly versions.");
        Type projectType = build.GetType("Microsoft.Build.Evaluation.Project", throwOnError: true)!;
        Type collectionType = build.GetType("Microsoft.Build.Evaluation.ProjectCollection", throwOnError: true)!;
        object collection = Activator.CreateInstance(collectionType)!;
        try
        {
            object? project = globalProperties.Count == 0
                ? collectionType.GetMethod("LoadProject", [typeof(string)])?.Invoke(collection, [projectPath])
                : LoadProjectWithGlobals(collectionType, collection, projectPath, globalProperties);
            if (project is null) throw new InvalidDataException("ProjectCollection.LoadProject returned no project.");
            string? effectiveTargetFramework = GetPropertyValue(projectType, project, "TargetFramework");
            string? effectiveConfiguration = GetPropertyValue(projectType, project, "Configuration");
            if (globalPropertiesPath is not null &&
                (globalProperties.GetValueOrDefault("TargetFramework") != effectiveTargetFramework ||
                 globalProperties.GetValueOrDefault("Configuration") != effectiveConfiguration))
                throw new InvalidDataException("Evaluated TFM/configuration differs from the exact supplied build globals.");
            ItemInventory evaluationInventory = ObserveEvaluatedItems(projectType, project, projectPath,
                sandboxRoot, ref totalInputBytes);
            List<object> imports = new List<object>();
            Dictionary<ImportSite, int> resolvedBySite = new Dictionary<ImportSite, int>();
            Dictionary<string, object> importXmlByPath = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, byte[]> observedXmlBytesByPath = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            importXmlByPath[Path.GetFullPath(projectPath)] = projectType.GetProperty("Xml")?.GetValue(project)
                ?? throw new InvalidDataException("Project XML was unavailable.");
            observedXmlBytesByPath[Path.GetFullPath(projectPath)] = projectBytes;
            long importedBytesTotal = 0;
            object importValues = projectType.GetProperty("Imports")?.GetValue(project)
                ?? throw new InvalidDataException("Project.Imports was unavailable.");
            foreach (object resolved in (IEnumerable)importValues)
            {
                if (imports.Count >= MaxImports) throw new InvalidDataException("Resolved import count exceeded the probe bound.");
                Type resolvedType = resolved.GetType();
                object? importedProject = resolvedType.GetProperty("ImportedProject")?.GetValue(resolved);
                object? importingElement = resolvedType.GetProperty("ImportingElement")?.GetValue(resolved);
                string importedPath = GetString(importedProject, "FullPath") ??
                    throw new InvalidDataException("Resolved import has no imported-project path.");
                importedPath = Path.GetFullPath(importedPath);
                EnsureInsideSandbox(sandboxRoot, importedPath);
                EnsureOrdinaryPath(sandboxRoot, importedPath, mustExist: true);
                byte[] importedBytes = ReadBounded(importedPath, MaxInputBytes);
                importedBytesTotal = checked(importedBytesTotal + importedBytes.LongLength);
                totalInputBytes = checked(totalInputBytes + importedBytes.LongLength);
                if (totalInputBytes > MaxTotalInputBytes)
                    throw new InvalidDataException("Resolved import bytes exceeded the total input bound.");
                object? location = importingElement?.GetType().GetProperty("Location")?.GetValue(importingElement);
                string importerPath = GetString(location, "File") ??
                    throw new InvalidDataException("Resolved import had no importer path.");
                importerPath = Path.GetFullPath(importerPath);
                EnsureInsideSandbox(sandboxRoot, importerPath);
                EnsureOrdinaryPath(sandboxRoot, importerPath, mustExist: true);
                byte[] importerBytes = ReadBounded(importerPath, MaxInputBytes);
                totalInputBytes = checked(totalInputBytes + importerBytes.LongLength);
                if (totalInputBytes > MaxTotalInputBytes)
                    throw new InvalidDataException("Observer input bytes exceeded the total input bound.");
                string importerRelativePath = Path.GetRelativePath(sandboxRoot, importerPath).Replace('\\', '/');
                string? projectExpression = GetString(importingElement, "Project");
                int? importerLine = GetInt(location, "Line");
                if (importerLine is { } line && projectExpression is not null)
                {
                    ImportSite site = new ImportSite(importerRelativePath, line, projectExpression);
                    resolvedBySite[site] = resolvedBySite.GetValueOrDefault(site) + 1;
                }
                object? importedXml = importedProject;
                if (importedXml?.GetType().GetProperty("Imports") is null)
                    importedXml = importedProject?.GetType().GetProperty("Xml")?.GetValue(importedProject);
                if (importedXml is not null) importXmlByPath.TryAdd(importedPath, importedXml);
                observedXmlBytesByPath.TryAdd(importedPath, importedBytes);
                imports.Add(new
                {
                    importedRelativePath = Path.GetRelativePath(sandboxRoot, importedPath).Replace('\\', '/'),
                    importedBytes = importedBytes.LongLength,
                    importedSha256 = Convert.ToHexStringLower(SHA256.HashData(importedBytes)),
                    importerRelativePath,
                    importerBytes = importerBytes.LongLength,
                    importerSha256 = Convert.ToHexStringLower(SHA256.HashData(importerBytes)),
                    importerLine,
                    projectExpression,
                    condition = GetString(importingElement, "Condition")
                });
            }

            MethodInfo? isConditionTrue = projectType.GetMethod("IsConditionTrue", [typeof(string)]);
            MethodInfo? expandString = projectType.GetMethod("ExpandString", [typeof(string)]);
            List<(ImportSite? Site, string? Expression, string Condition, string? Expanded, bool? ConditionValue)> rawAttempts = new List<(ImportSite? Site, string? Expression, string Condition, string? Expanded,
                bool? ConditionValue)>();
            foreach ((string importXmlPath, object xml) in importXmlByPath)
            {
                string importXmlRelativePath = Path.GetRelativePath(sandboxRoot, importXmlPath).Replace('\\', '/');
                object importValuesForFile = xml.GetType().GetProperty("Imports")?.GetValue(xml)
                    ?? throw new InvalidDataException("Imported XML imports were unavailable.");
                foreach (object importElement in (IEnumerable)importValuesForFile)
                {
                    if (rawAttempts.Count >= MaxImports)
                        throw new InvalidDataException("Import-attempt count exceeded the probe bound.");
                    string? expression = GetString(importElement, "Project");
                    string condition = GetString(importElement, "Condition") ?? string.Empty;
                    object? location = importElement.GetType().GetProperty("Location")?.GetValue(importElement);
                    string? importerPath = GetString(location, "File");
                    int? line = GetInt(location, "Line");
                    string importerRelativePath = importerPath is null
                        ? importXmlRelativePath
                        : Path.GetRelativePath(sandboxRoot, Path.GetFullPath(importerPath)).Replace('\\', '/');
                    ImportSite? site = line is { } importLine && expression is not null
                        ? new ImportSite(importerRelativePath, importLine, expression)
                        : null;
                    bool? conditionValue = TryConditionValue(isConditionTrue, project, condition);
                    string? expanded = expression is null ? null : TryExpandString(expandString, project, expression);
                    rawAttempts.Add((site, expression, condition, expanded, conditionValue));
                }
            }
            Dictionary<ImportSite, int> attemptSiteCounts = rawAttempts.Where(row => row.Site is not null)
                .GroupBy(row => row.Site!).ToDictionary(group => group.Key, group => group.Count());
            object[] explicitAttempts = rawAttempts.Select(row =>
            {
                int resolvedCount = row.Site is { } site ? resolvedBySite.GetValueOrDefault(site) : 0;
                // A wildcard import may resolve to multiple edges from one unique XML site.
                // Ambiguity is about source-site correlation, not the number of matched files.
                bool ambiguous = row.Site is null || attemptSiteCounts.GetValueOrDefault(row.Site!) != 1;
                return new
                {
                    declarationKind = "ExplicitImport",
                    importerRelativePath = row.Site?.ImporterRelativePath,
                    line = row.Site?.Line,
                    expression = row.Expression,
                    condition = row.Condition,
                    diagnosticConditionValue = row.ConditionValue,
                    conditionEvaluation = row.Condition.Length == 0 ? "EmptyCondition" :
                        row.ConditionValue is null ? "Unavailable" : "PostEvaluationDiagnosticOnly",
                    expandedExpression = row.Expanded,
                    resolvedEdgeCount = resolvedCount,
                    resolvedEdge = ambiguous ? (bool?)null : resolvedCount > 0,
                    edgeCorrelation = ambiguous ? "Ambiguous" : resolvedCount > 0 ? "Matched" : "NoResolvedEdge",
                    attemptObservation = ambiguous ? "CorrelationAmbiguous" : resolvedCount > 0 ? "ResolvedEdgeObserved" : "NoResolvedEdgeObserved"
                };
            }).ToArray();
            object[] sdkDeclarations = observedXmlBytesByPath.SelectMany(pair =>
                ObserveSdkDeclarations(pair.Value, Path.GetRelativePath(sandboxRoot, pair.Key).Replace('\\', '/'),
                    sandboxRoot, sdkDirectory, imports))
                .Cast<object>().ToArray();
            object[] attempts = explicitAttempts.Concat(sdkDeclarations).ToArray();
            bool ambiguousCorrelation = explicitAttempts.Any(row =>
                (string?)row.GetType().GetProperty("edgeCorrelation")?.GetValue(row) == "Ambiguous");
            string importAttemptCoverage = ambiguousCorrelation
                ? "IncompleteAmbiguousCorrelation"
                : "LoadedImportDeclarationsObservedNoHistoricalAttemptProof";
            object payload = new
            {
                schema = "circuitweave.msbuild-import-observation/v2",
                status = ambiguousCorrelation ? "Incomplete" : "Observed",
                scope = "ResolvedEdgesOnly",
                importAttemptCoverage,
                sdkClosure = "NotEstablished",
                sdkClosureComplete = false,
                runId,
                projectRelativePath = Path.GetRelativePath(sandboxRoot, projectPath).Replace('\\', '/'),
                projectBytes = projectBytes.LongLength,
                projectSha256 = Convert.ToHexStringLower(SHA256.HashData(projectBytes)),
                sdkVersion,
                observationRequestSha256,
                sourceTreeSha256,
                packageInputSha256,
                sdkManifestSha256,
                projectAssetsSha256,
                buildRequestSha256,
                globalProperties = globalProperties.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(pair => new { name = pair.Key, value = pair.Value }).ToArray(),
                globalPropertiesSource = globalPropertiesPath is null ? "SyntheticFixture" : "ExactBuildArgumentsSuppliedContext",
                effectiveTargetFramework,
                effectiveConfiguration,
                evaluationCoverage = "LoadedRootOnly",
                evaluatedProjectNodes = new[]
                {
                    new
                    {
                        projectRelativePath = Path.GetRelativePath(sandboxRoot, projectPath).Replace('\\', '/'),
                        globalProperties = globalProperties.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                            .Select(pair => new { name = pair.Key, value = pair.Value }).ToArray(),
                        globalPropertiesSource = globalPropertiesPath is null ? "SyntheticFixture" : "ExactBuildArgumentsSuppliedContext",
                        targetFramework = effectiveTargetFramework,
                        configuration = effectiveConfiguration,
                        evaluatedItems = evaluationInventory.Items,
                        itemCount = evaluationInventory.ItemCount,
                        itemInventoryCoverage = evaluationInventory.Coverage
                    }
                },
                unobservedEvaluationFacts = new[]
                {
                    "ProjectReference child nodes and their effective global properties",
                    "MSBuild target-time item mutations and execution order",
                    "Complete Update/Remove item history and precedence",
                    "Resolved Csc ReferencePath and actual Csc byte consumption"
                },
                generatedNuGetFiles = generatedInputRows,
                msbuild = new
                {
                    buildAssemblyVersion = buildVersion.ToString(),
                    buildAssemblyBytes = buildBytes.LongLength,
                    buildAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(buildBytes)),
                    frameworkAssemblyVersion = frameworkVersion.ToString(),
                    frameworkAssemblyBytes = frameworkBytes.LongLength,
                    frameworkAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(frameworkBytes))
                },
                resolvedImportCount = imports.Count,
                resolvedImports = imports,
                importAttempts = attempts,
                rootImportAttempts = attempts.Where(row => GetString(row, "importerRelativePath") ==
                    Path.GetRelativePath(sandboxRoot, projectPath).Replace('\\', '/')).ToArray(),
                sdkDeclarations,
                totalInputBytes,
                resolvedImportBytes = importedBytesTotal,
                targetExecutionRequested = false,
                buildRequested = false,
                restoreRequested = false,
                cscRequested = false
            };
            byte[] output = JsonSerializer.SerializeToUtf8Bytes(payload);
            if (output.Length > MaxOutputBytes) throw new InvalidDataException("Observer receipt exceeded the output bound.");
            EnsureOrdinaryPath(sandboxRoot, outputPath, mustExist: false);
            File.WriteAllBytes(outputPath, output);
            return 0;
        }
        finally
        {
            collectionType.GetMethod("UnloadAllProjects")?.Invoke(collection, null);
        }

    }

    private static string? GetString(object? value, string propertyName) =>
        value?.GetType().GetProperty(propertyName)?.GetValue(value) as string;

    private sealed record ItemInventory(object[] Items, int ItemCount, string Coverage);

    private static ItemInventory ObserveEvaluatedItems(Type projectType, object project, string projectPath,
        string sandboxRoot, ref long totalInputBytes)
    {
        string[] selectedKinds = ["Compile", "Reference", "FrameworkReference", "PackageReference", "ProjectReference"];
        string[] selectedMetadata = ["Aliases", "AutoGen", "DependentUpon", "Generated", "Link",
            "Private", "ReferenceOutputAssembly", "SetTargetFramework", "AdditionalProperties",
            "GlobalPropertiesToRemove", "DefiningProjectFullPath"];
        MethodInfo getItems = projectType.GetMethod("GetItems", [typeof(string)])
            ?? throw new InvalidDataException("Evaluated Project.GetItems(string) was unavailable.");
        List<object> result = new List<object>();
        foreach (string itemType in selectedKinds)
        {
            object itemsForType = getItems.Invoke(project, [itemType])
                ?? throw new InvalidDataException("Evaluated Project.GetItems returned null for " + itemType + ".");
            foreach (object item in (IEnumerable)itemsForType)
            {
                if (result.Count >= MaxEvaluatedItems)
                    throw new InvalidDataException("Evaluated Compile/Reference inventory exceeded its item bound.");
                string include = GetString(item, "EvaluatedInclude") ??
                    throw new InvalidDataException("Evaluated item has no Include identity.");
                if (include.Length > 8192) throw new InvalidDataException("Evaluated item identity exceeded its string bound.");
                MethodInfo? getMetadata = item.GetType().GetMethod("GetMetadataValue", [typeof(string)]);
                if (getMetadata is null) throw new InvalidDataException("Evaluated item metadata reader was unavailable.");
                List<object> metadata = new List<object>();
                foreach (string name in selectedMetadata)
                {
                    string? value = getMetadata.Invoke(item, [name]) as string;
                    if (string.IsNullOrEmpty(value)) continue;
                    if (value.Length > 8192) throw new InvalidDataException("Evaluated item metadata exceeded its string bound.");
                    metadata.Add(new { name, value });
                    if (metadata.Count > MaxSelectedMetadata)
                        throw new InvalidDataException("Selected evaluated item metadata exceeded its bound.");
                }
                string? observedPath = null;
                long? observedBytes = null;
                string? observedSha256 = null;
                string fileObservation = "NotAFilePath";
                if (itemType.Equals("Compile", StringComparison.OrdinalIgnoreCase) ||
                    itemType.Equals("Reference", StringComparison.OrdinalIgnoreCase))
                {
                    bool pathLike = Path.IsPathRooted(include) || include.Contains(Path.DirectorySeparatorChar) ||
                        include.Contains(Path.AltDirectorySeparatorChar) ||
                        include.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                        include.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                        include.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    if (pathLike)
                    {
                        string candidate = Path.GetFullPath(Path.IsPathRooted(include)
                            ? include : Path.Combine(Path.GetDirectoryName(projectPath)!, include));
                        if (!IsInsideSandbox(sandboxRoot, candidate))
                            fileObservation = "OutsideSandboxNotRead";
                        else if (!File.Exists(candidate))
                            fileObservation = "PathNotFoundAtEvaluationSnapshot";
                        else
                        {
                            EnsureOrdinaryPath(sandboxRoot, candidate, mustExist: true);
                            byte[] bytes = ReadBounded(candidate, MaxInputBytes);
                            totalInputBytes = checked(totalInputBytes + bytes.LongLength);
                            if (totalInputBytes > MaxTotalInputBytes)
                                throw new InvalidDataException("Evaluated item bytes exceeded the total input byte bound.");
                            observedPath = Path.GetRelativePath(sandboxRoot, candidate).Replace('\\', '/');
                            observedBytes = bytes.LongLength;
                            observedSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
                            fileObservation = "ExactSandboxFileBytesAtPostEvaluationRead";
                        }
                    }
                }
                result.Add(new
                {
                    itemType,
                    evaluatedInclude = include,
                    metadata,
                    observedRelativePath = observedPath,
                    observedBytes,
                    observedSha256,
                    fileObservation
                });
            }
        }
        return new ItemInventory(result.ToArray(), result.Count, "EvaluatedItemsOnlyNoCscOrTargetExecution");
    }

    private static bool IsInsideSandbox(string root, string path)
    {
        string relative = Path.GetRelativePath(root, Path.GetFullPath(path));
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative);
    }

    private static bool? TryConditionValue(MethodInfo? method, object project, string condition)
    {
        if (condition.Length == 0) return true;
        try { return method?.Invoke(project, [condition]) as bool?; }
        catch (TargetInvocationException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private static string? TryExpandString(MethodInfo? method, object project, string expression)
    {
        try { return method?.Invoke(project, [expression]) as string; }
        catch (TargetInvocationException) { return null; }
        catch (ArgumentException) { return null; }
    }

    private sealed record ImportSite(string ImporterRelativePath, int Line, string Expression);

    private static IEnumerable<object> ObserveSdkDeclarations(byte[] xmlBytes, string importerRelativePath,
        string sandboxRoot, string sdkDirectory, IReadOnlyList<object> resolvedImports)
    {
        using MemoryStream stream = new MemoryStream(xmlBytes, writable: false);
        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxInputBytes,
            IgnoreComments = true,
            IgnoreWhitespace = true
        });
        XDocument document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        XElement? root = document.Root;
        if (root is null || !root.Name.LocalName.Equals("Project", StringComparison.OrdinalIgnoreCase))
            yield break;

        string? sdkAttribute = (string?)root.Attribute("Sdk");
        if (!string.IsNullOrWhiteSpace(sdkAttribute))
        {
            IXmlLineInfo lineInfo = root;
            foreach (string sdk in sdkAttribute.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] nameAndVersion = sdk.Split('/', 2, StringSplitOptions.TrimEntries);
                (int count, string correlation, string observation) = CorrelateRootSdkImports(
                    importerRelativePath, nameAndVersion[0], nameAndVersion.Length == 2 ? nameAndVersion[1] : null,
                    sandboxRoot, sdkDirectory, resolvedImports);
                yield return new
                {
                    declarationKind = "ProjectSdkAttribute",
                    importerRelativePath,
                    line = lineInfo.HasLineInfo() ? lineInfo.LineNumber : (int?)null,
                    expression = nameAndVersion[0],
                    version = nameAndVersion.Length == 2 ? nameAndVersion[1] : null,
                    condition = (string?)root.Attribute("Condition") ?? string.Empty,
                    diagnosticConditionValue = (string?)root.Attribute("Condition") is { Length: > 0 } condition
                        ? (bool?)null : true,
                    conditionEvaluation = (string?)root.Attribute("Condition") is { Length: > 0 }
                        ? "Unavailable" : "EmptyCondition",
                    expandedExpression = (string?)null,
                    resolvedEdgeCount = count,
                    resolvedEdge = count == 2 ? (bool?)true : count == 0 ? (bool?)false : null,
                    edgeCorrelation = correlation,
                    attemptObservation = observation
                };
            }
        }

        foreach (XElement sdkElement in root.Descendants().Where(element =>
                     element.Name.LocalName.Equals("Sdk", StringComparison.OrdinalIgnoreCase)))
        {
            string? name = (string?)sdkElement.Attribute("Name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            IXmlLineInfo lineInfo = sdkElement;
            string condition = (string?)sdkElement.Attribute("Condition") ?? string.Empty;
            (int resolvedCount, string edgeCorrelation, string attemptObservation) =
                CorrelateRootSdkImports(importerRelativePath, name, (string?)sdkElement.Attribute("Version"),
                    sandboxRoot, sdkDirectory, resolvedImports);
            yield return new
            {
                declarationKind = "SdkElement",
                importerRelativePath,
                line = lineInfo.HasLineInfo() ? lineInfo.LineNumber : (int?)null,
                expression = name,
                version = (string?)sdkElement.Attribute("Version"),
                condition,
                diagnosticConditionValue = condition.Length == 0 ? (bool?)true : null,
                conditionEvaluation = condition.Length == 0 ? "EmptyCondition" : "Unavailable",
                expandedExpression = (string?)null,
                resolvedEdgeCount = resolvedCount,
                resolvedEdge = resolvedCount == 2 ? (bool?)true : resolvedCount == 0 ? (bool?)false : null,
                edgeCorrelation,
                attemptObservation
            };
        }
    }

    internal static (int Count, string Correlation, string Observation) CorrelateRootSdkImports(
        string importerRelativePath, string sdkName, string? declaredVersion, string sandboxRoot,
        string sdkDirectory, IReadOnlyList<object> resolvedImports)
    {
        // Correlate only the ordinary unversioned root-SDK pattern. The observed root project must
        // have imported both standard entry points from the exact pinned SDK directory. This is a
        // bounded edge correlation, not evidence that the full SDK/import closure was observed.
        if (!string.IsNullOrEmpty(declaredVersion) || string.IsNullOrWhiteSpace(sdkName) ||
            sdkName is "." or ".." || Path.IsPathRooted(sdkName) ||
            sdkName.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0 ||
            sdkName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return (0, "NotCorrelated", "SdkDeclarationObservedResolutionNotCorrelated");

        string sdkRoot = Path.GetFullPath(Path.Combine(sdkDirectory, "Sdks", sdkName));
        string[] expected =
        [
            Path.GetFullPath(Path.Combine(sdkRoot, "Sdk", "Sdk.props")),
            Path.GetFullPath(Path.Combine(sdkRoot, "Sdk", "Sdk.targets"))
        ];
        HashSet<string> observed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (object row in resolvedImports)
        {
            Type rowType = row.GetType();
            string? rowImporter = rowType.GetProperty("importerRelativePath")?.GetValue(row) as string;
            string? expression = rowType.GetProperty("projectExpression")?.GetValue(row) as string;
            string? relativePath = rowType.GetProperty("importedRelativePath")?.GetValue(row) as string;
            if (!string.Equals(rowImporter, importerRelativePath, StringComparison.Ordinal) ||
                expression is not ("Sdk.props" or "Sdk.targets") || string.IsNullOrWhiteSpace(relativePath))
                continue;
            string importedPath = Path.GetFullPath(Path.Combine(sandboxRoot,
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (Path.GetRelativePath(sandboxRoot, importedPath).StartsWith("..", StringComparison.Ordinal) ||
                !expected.Contains(importedPath, StringComparer.OrdinalIgnoreCase))
                continue;
            observed.Add(importedPath);
        }

        return observed.Count switch
        {
            2 => (2, "Matched", "ResolvedSdkRootPropsAndTargetsObserved"),
            1 => (1, "Partial", "OnlyOneResolvedSdkRootEntryPointObserved"),
            _ => (0, "NoResolvedEdge", "SdkDeclarationObservedNoResolvedRootEntryPoint")
        };
    }

    private static object LoadProjectWithGlobals(Type collectionType, object collection, string projectPath,
        Dictionary<string, string> globalProperties)
    {
        MethodInfo? method = collectionType.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .FirstOrDefault(candidate =>
            {
                if (candidate.Name != "LoadProject") return false;
                ParameterInfo[] parameters = candidate.GetParameters();
                return parameters.Length == 3 && parameters[0].ParameterType == typeof(string) &&
                    parameters[1].ParameterType.IsAssignableFrom(typeof(Dictionary<string, string>)) &&
                    parameters[2].ParameterType == typeof(string);
            });
        if (method is null)
            throw new InvalidDataException("Pinned Microsoft.Build does not expose LoadProject(string, IDictionary<string,string>, string).");
        return method.Invoke(collection, [projectPath, globalProperties, null]) ??
            throw new InvalidDataException("ProjectCollection.LoadProject with global properties returned no project.");
    }

    private static string? GetPropertyValue(Type projectType, object project, string propertyName) =>
        projectType.GetMethod("GetPropertyValue", [typeof(string)])?.Invoke(project, [propertyName]) as string;

    private static string ResolveRelativePath(string root, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new InvalidDataException("Observation request path must be a non-empty sandbox-relative path.");
        string full = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureInsideSandbox(root, full);
        EnsureOrdinaryPath(root, full, mustExist: true);
        return full;
    }

    private static int? GetInt(object? value, string propertyName)
    {
        object? raw = value?.GetType().GetProperty(propertyName)?.GetValue(value);
        return raw is int number ? number : null;
    }

    private static byte[] ReadBounded(string path, long maximumBytes)
    {
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.Length < 0 || info.Length > maximumBytes)
            throw new InvalidDataException("Observer input is missing or exceeds its byte bound: " + path);
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != info.Length || bytes.LongLength > maximumBytes)
            throw new InvalidDataException("Observer input changed or exceeded its byte bound: " + path);
        return bytes;
    }

    private static void EnsureInsideSandbox(string root, string path)
    {
        string full = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(root, full);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
            throw new InvalidDataException("Observer path escaped the host sandbox: " + full);
    }

    private static void EnsureOrdinaryPath(string root, string path, bool mustExist)
    {
        EnsureInsideSandbox(root, path);
        string full = Path.GetFullPath(path);
        string? current = Path.GetDirectoryName(full);
        while (current is not null)
        {
            if (Directory.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Observer path contains a directory reparse point: " + current);
            if (string.Equals(Path.TrimEndingDirectorySeparator(current), root, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current);
        }
        if (mustExist)
        {
            if (!File.Exists(full) && !Directory.Exists(full)) throw new FileNotFoundException("Observer input is missing.", full);
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Observer input is a reparse point: " + full);
        }
    }
}
