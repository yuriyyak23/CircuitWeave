using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsMsBuildEvaluationV1(
    IReadOnlyList<string> CompileFiles, IReadOnlyList<string> AnalyzerFiles, IReadOnlyList<string> AdditionalFiles,
    IReadOnlyList<string> AnalyzerConfigFiles, IReadOnlyList<string> EmbeddedFiles,
    IReadOnlyList<string> Defines, IReadOnlyList<string> NoneFiles,
    IReadOnlyList<CSharpHlsMsBuildGeneratedCompileSourceV1> GeneratedCompileSources,
    IReadOnlyList<string> EmbeddedResourceFiles,
    IReadOnlyDictionary<string, string?> EvaluatedProperties,
    IReadOnlyList<CSharpHlsMsBuildProjectReferenceV1> ProjectReferences,
    IReadOnlyList<string> MetadataReferenceFiles,
    IReadOnlyList<string> TargetResolvedAnalyzerFiles);
internal sealed record CSharpHlsMsBuildGeneratedCompileSourceV1(string Path, string Sha256, string Base64);
internal sealed record CSharpHlsMsBuildProjectReferenceV1(string FullPath, string SetTargetFramework,
    string NearestTargetFramework, string SetConfiguration, string UndefineProperties,
    bool HasSingleTargetFramework, string Platform,
    IReadOnlyList<string> GlobalPropertiesToRemove, IReadOnlyList<string> SdkGlobalPropertiesToRemove);

/// <summary>
/// Runs only the pinned SDK's PrepareForBuild target for a project that has already
/// passed the strict static project allowlist. Only the two exact pinned Directory.Build
/// files can reach this process when explicitly enabled by capture preflight.
/// </summary>
internal static class CSharpHlsMsBuildEvaluatorV1
{
    private const int MaxOutputChars = 16 * 1024 * 1024;
    private static readonly string[] QueriedProperties =
    [
        "TargetFramework", "Configuration", "DefineConstants", "AssemblyName", "LangVersion",
        "TargetFrameworkIdentifier",
        "IsRoslynComponent", "EnforceExtendedAnalyzerRules", "GeneratePackageOnBuild", "NoWarn",
        "EnableDefaultCompileItems", "ImplicitUsings", "Nullable", "OutputType",
        "GenerateAssemblyInfo", "GenerateTargetFrameworkAttribute", "GeneratedAssemblyInfoFile",
        "TargetFrameworkMonikerAssemblyAttributesPath", "GeneratedGlobalUsingsFile", "OutputPath",
        "BaseIntermediateOutputPath", "MSBuildProjectExtensionsPath", "BaseOutputPath",
        "AllowUnsafeBlocks", "CheckForOverflowUnderflow", "TreatWarningsAsErrors",
        "SkipGlobalAnalyzerConfigForPackage", "SkipAddAllResxFilesAsAdditionalFiles",
        "MicrosoftCodeAnalysisAnalyzersRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion",
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion",
        "_GlobalPropertiesToRemoveFromProjectReferences"
    ];

    public static string DotnetRoot => new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent?.Parent?.FullName
        ?? throw new InvalidDataException("Cannot resolve the runtime's dotnet root.");

    public static CSharpHlsMsBuildEvaluationV1 Evaluate(string projectPath, string targetFramework,
        string configuration, string pinnedSdkVersion, IReadOnlyList<string>? expectedCompileFiles,
        IReadOnlyList<string>? expectedAnalyzerFiles,
        IReadOnlyList<string>? expectedAdditionalFiles, IReadOnlyList<string>? expectedAnalyzerConfigFiles,
        IReadOnlyList<string>? expectedEmbeddedFiles,
        IReadOnlyDictionary<string, string> expectedProperties,
        string? pinnedDotnetRoot = null, bool allowApprovedDirectoryBuildImports = false,
        bool useSdkRoslynForCompanionFalseProfile = false,
        bool setTargetFrameworkGlobally = true, bool queryProjectReferences = false,
        string? projectExtensionsPathForReferenceQuery = null, bool queryMetadataReferences = false,
        string? nuGetPackageRootForReferenceQuery = null,
        string? projectExtensionsPathForEvaluation = null,
        IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? incomingGlobalProperties = null,
        bool queryTargetResolvedAnalyzers = false)
    {
        if (queryTargetResolvedAnalyzers &&
            (queryProjectReferences || queryMetadataReferences || allowApprovedDirectoryBuildImports ||
             useSdkRoslynForCompanionFalseProfile || !setTargetFrameworkGlobally ||
             expectedCompileFiles is not null || expectedAnalyzerFiles is not null ||
             expectedAdditionalFiles is not null || expectedAnalyzerConfigFiles is not null ||
             expectedEmbeddedFiles is not null || incomingGlobalProperties is not null ||
             (expectedProperties?.Count ?? 0) != 0))
            throw new ArgumentException("Target-resolved analyzer query is a separate diagnostic-only evaluation.");
        using IDisposable pathBoundary = AppContainerPathBoundaryV1.BeginCaptureScope();
        string runtimeRoot = string.IsNullOrWhiteSpace(pinnedDotnetRoot)
            ? DotnetRoot : Path.GetFullPath(pinnedDotnetRoot);
        if (!Path.IsPathFullyQualified(runtimeRoot) || !Directory.Exists(runtimeRoot))
            throw new InvalidDataException("Pinned .NET SDK root must be an existing absolute directory.");
        string dotnetHost = Path.Combine(runtimeRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string sdkDirectory = Path.Combine(runtimeRoot, "sdk", pinnedSdkVersion);
        string msbuildDll = Path.Combine(sdkDirectory, "MSBuild.dll");
        if (!File.Exists(dotnetHost) || !File.Exists(msbuildDll) || !Directory.Exists(Path.Combine(sdkDirectory, "Sdks")))
            throw new InvalidDataException("Pinned .NET SDK/MSBuild is not installed beside the active runtime: " + pinnedSdkVersion);

        string evaluationRoot = AppContainerPathBoundaryV1.CreateTemporaryDirectory("hls-eval-");
            string evaluationAppData = Path.Combine(evaluationRoot, "appdata");
            string evaluationLocalAppData = Path.Combine(evaluationRoot, "localappdata");
            Directory.CreateDirectory(evaluationAppData);
            Directory.CreateDirectory(evaluationLocalAppData);
        try
        {
            EnsureNoReparse(evaluationRoot);
            string obj = Path.Combine(evaluationRoot, "obj");
            string bin = Path.Combine(evaluationRoot, "bin");
            ProcessStartInfo start = new(dotnetHost)
            {
                WorkingDirectory = Path.GetDirectoryName(projectPath)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.Environment.Clear();
            SetEnvironment(start, "DOTNET_ROOT", runtimeRoot);
            SetEnvironment(start, "DOTNET_ROOT(x86)", runtimeRoot);
            SetEnvironment(start, "DOTNET_MULTILEVEL_LOOKUP", "0");
            // The isolated Linux evaluator runs in a minimal, pinned runtime namespace with
            // no ambient ICU packages. Keep SDK evaluation independent of the host distro's
            // globalization libraries; Studio sets the same policy for the outer CLI process.
            SetEnvironment(start, "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1");
            SetEnvironment(start, "DOTNET_CLI_TELEMETRY_OPTOUT", "1");
            SetEnvironment(start, "DOTNET_NOLOGO", "1");
            SetEnvironment(start, "DOTNET_CLI_HOME", evaluationRoot);
            SetEnvironment(start, "HOME", evaluationRoot);
            SetEnvironment(start, "USERPROFILE", evaluationRoot);
            SetEnvironment(start, "APPDATA", evaluationAppData);
            SetEnvironment(start, "LOCALAPPDATA", evaluationLocalAppData);
            SetEnvironment(start, "TEMP", evaluationRoot);
            SetEnvironment(start, "TMP", evaluationRoot);
            SetEnvironment(start, "MSBuildSDKsPath", Path.Combine(sdkDirectory, "Sdks"));
            if (OperatingSystem.IsWindows())
            {
                string? systemRoot = Environment.GetEnvironmentVariable("SystemRoot");
                if (string.IsNullOrWhiteSpace(systemRoot))
                    throw new InvalidDataException("SystemRoot is required for the isolated MSBuild process.");
                SetEnvironment(start, "SystemRoot", systemRoot);
                SetEnvironment(start, "WINDIR", systemRoot);
                SetEnvironment(start, "PATH", runtimeRoot + Path.PathSeparator + Path.Combine(systemRoot, "System32"));
            }
            else
                SetEnvironment(start, "PATH", runtimeRoot);

            start.ArgumentList.Add("exec");
            start.ArgumentList.Add(msbuildDll);
            start.ArgumentList.Add(projectPath);
            start.ArgumentList.Add("-nologo");
            start.ArgumentList.Add("-verbosity:quiet");
            start.ArgumentList.Add(queryTargetResolvedAnalyzers
                ? "-target:ResolveTargetingPackAssets;ResolveLockFileAnalyzers"
                : "-target:PrepareForBuild;GenerateAssemblyInfo;GenerateTargetFrameworkMonikerAttribute;GenerateGlobalUsings" +
                  (queryProjectReferences ? ";PrepareProjectReferences" : "") +
                  (queryMetadataReferences ? ";ResolveReferences" : ""));
            if (setTargetFrameworkGlobally)
                start.ArgumentList.Add("-property:TargetFramework=" + targetFramework);
            start.ArgumentList.Add("-property:Configuration=" + configuration);
            // Capture evaluates each graph node independently and pins its ProjectReference
            // outputs itself; never invoke a child build from the parent evaluation.
            start.ArgumentList.Add("-property:BuildProjectReferences=false");
            if (useSdkRoslynForCompanionFalseProfile)
                start.ArgumentList.Add("-property:UseSdkRoslynForCompanion=false");
            if (incomingGlobalProperties is not null)
                foreach (CSharpHlsProjectGlobalPropertyV1 property in incomingGlobalProperties)
                {
                    // MSBuild's command-line property switch uses semicolons to
                    // separate assignments. Preserve the typed DefineConstants list
                    // as one global property value by escaping its list separators.
                    string commandLineValue = property.Name == "DefineConstants"
                        ? property.Value.Replace(";", "%3B", StringComparison.Ordinal)
                        : property.Value;
                    start.ArgumentList.Add("-property:" + property.Name + "=" + commandLineValue);
                }
            start.ArgumentList.Add("-property:BaseIntermediateOutputPath=" + obj + Path.DirectorySeparatorChar);
            string projectExtensionsRoot = queryProjectReferences || queryMetadataReferences
                ? Path.GetFullPath(projectExtensionsPathForReferenceQuery ?? throw new InvalidDataException(
                    "SDK reference queries require the verified existing MSBuildProjectExtensionsPath."))
                : string.IsNullOrWhiteSpace(projectExtensionsPathForEvaluation) ? obj
                    : Path.GetFullPath(projectExtensionsPathForEvaluation);
            bool verifiedProjectExtensionsPath = queryProjectReferences || queryMetadataReferences ||
                !string.IsNullOrWhiteSpace(projectExtensionsPathForEvaluation);
            if (verifiedProjectExtensionsPath && !Directory.Exists(projectExtensionsRoot))
                throw new InvalidDataException("Pinned SDK MSBuildProjectExtensionsPath directory is missing.");
            if (!verifiedProjectExtensionsPath) Directory.CreateDirectory(projectExtensionsRoot);
            start.ArgumentList.Add("-property:MSBuildProjectExtensionsPath=" + projectExtensionsRoot + Path.DirectorySeparatorChar);
            if (!string.IsNullOrWhiteSpace(nuGetPackageRootForReferenceQuery))
            {
                string packageRoot = Path.GetFullPath(nuGetPackageRootForReferenceQuery);
                if (!Directory.Exists(packageRoot))
                    throw new InvalidDataException("Pinned NuGet package root for SDK evaluation is missing.");
                // ProjectReference child builds may remove NuGet global properties from
                // incoming edges. Carry only the restore-selected package root through
                // the scrubbed process environment so those child evaluations remain
                // rooted in the captured assets, not the caller's ambient NuGet config.
                SetEnvironment(start, "NUGET_PACKAGES", packageRoot);
                start.ArgumentList.Add("-property:RestorePackagesPath=" + packageRoot);
                start.ArgumentList.Add("-property:NuGetPackageRoot=" + packageRoot + Path.DirectorySeparatorChar);
            }
            start.ArgumentList.Add("-property:BaseOutputPath=" + bin + Path.DirectorySeparatorChar);
            if (allowApprovedDirectoryBuildImports)
            {
                // Keep output effects inside the isolated evaluator even though the
                // approved props point real builds at project-local .artifacts.
                start.ArgumentList.Add("-property:OutputPath=" + bin + Path.DirectorySeparatorChar);
            }
            else
            {
                start.ArgumentList.Add("-property:ImportDirectoryBuildProps=false");
                start.ArgumentList.Add("-property:ImportDirectoryBuildTargets=false");
            }
            foreach (string extensionPoint in new[]
            {
                "CustomBeforeMicrosoftCommonProps", "CustomAfterMicrosoftCommonProps",
                "CustomBeforeMicrosoftCommonTargets", "CustomAfterMicrosoftCommonTargets",
                "CustomBeforeMicrosoftCSharpTargets", "CustomAfterMicrosoftCSharpTargets",
                "CustomBeforeMicrosoftCommonCrossTargetingTargets", "CustomAfterMicrosoftCommonCrossTargetingTargets"
            })
                start.ArgumentList.Add("-property:" + extensionPoint + "=");
            start.ArgumentList.Add("-getProperty:" + string.Join(',', useSdkRoslynForCompanionFalseProfile
                ? QueriedProperties.Append("UseSdkRoslynForCompanion") : QueriedProperties));
            string queriedItems = queryTargetResolvedAnalyzers
                ? "-getItem:Analyzer"
                : allowApprovedDirectoryBuildImports
                ? "-getItem:Compile,Analyzer,AdditionalFiles,EditorConfigFiles,EmbeddedFiles,EmbeddedResource,None"
                : "-getItem:Compile,Analyzer,AdditionalFiles,EditorConfigFiles,EmbeddedFiles,EmbeddedResource";
            if (queryMetadataReferences) queriedItems += ",ReferencePath";
            if (useSdkRoslynForCompanionFalseProfile) queriedItems += ",AssemblyMetadata";
            bool validateRoslynComponent = expectedProperties.TryGetValue("IsRoslynComponent", out string? roslynComponentValue);
            if (validateRoslynComponent)
            {
                if (roslynComponentValue != "true")
                    throw new InvalidDataException("The pinned Roslyn component profile requires literal IsRoslynComponent=true.");
                queriedItems += ",ProjectCapability";
            }
            if (queryProjectReferences)
                queriedItems += ",_MSBuildProjectReferenceExistent";
            if (queryTargetResolvedAnalyzers)
                queriedItems += ",ResolvedAnalyzers";
            start.ArgumentList.Add(queriedItems);

            using Process process = new() { StartInfo = start, EnableRaisingEvents = true };
            if (!process.Start()) throw new InvalidDataException("Pinned SDK MSBuild process did not start.");
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
            try { process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                process.WaitForExit();
                throw new InvalidDataException("Pinned SDK evaluation exceeded the 30 second limit.");
            }
            string stdout = stdoutTask.GetAwaiter().GetResult();
            string stderr = stderrTask.GetAwaiter().GetResult();
            if (stdout.Length > MaxOutputChars || stderr.Length > 64 * 1024)
                throw new InvalidDataException("Pinned SDK evaluation output exceeded its bound.");
            if (process.ExitCode != 0)
            {
                string detail = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                if (detail.Length > 2048) detail = detail[..2048];
                throw new InvalidDataException("Pinned SDK evaluation refused project: " +
                    $"exit={process.ExitCode}; output={(string.IsNullOrWhiteSpace(detail) ? "<empty>" : detail)}");
            }

            using JsonDocument output = JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement properties = output.RootElement.GetProperty("Properties");
            if (queryTargetResolvedAnalyzers)
            {
                JsonElement resolvedItems = output.RootElement.GetProperty("Items").GetProperty("Analyzer");
                if (resolvedItems.ValueKind != JsonValueKind.Array || resolvedItems.GetArrayLength() > 256)
                    throw new InvalidDataException("Pinned SDK target-resolved Analyzer item count is outside limits.");
                StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
                string[] resolvedPaths = resolvedItems.EnumerateArray().Select(row => Path.GetFullPath(
                    row.GetProperty("FullPath").GetString() ??
                    throw new InvalidDataException("SDK ResolvedAnalyzers item has no full path."))).Order(comparer).ToArray();
                if (resolvedPaths.Distinct(comparer).Count() != resolvedPaths.Length)
                    throw new InvalidDataException("Pinned SDK emitted duplicate target-resolved Analyzer paths.");
                return new([], [], [], [], [], [], [], [], [], new Dictionary<string, string?>(), [], [], resolvedPaths);
            }
            foreach ((string name, string expected) in expectedProperties)
            {
                string? actual = properties.GetProperty(name).GetString();
                if (name == "DefineConstants")
                {
                    string[] expectedSymbols = expected.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    string[] actualSymbols = (actual ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (!expectedSymbols.All(symbol => actualSymbols.Contains(symbol, StringComparer.Ordinal)))
                        throw new InvalidDataException("Pinned SDK omitted a literal incoming DefineConstants symbol.");
                }
                else if (actual != expected)
                    throw new InvalidDataException("Pinned SDK evaluated an unexpected property: " + name);
            }
            if (validateRoslynComponent)
            {
                JsonElement capabilities = output.RootElement.GetProperty("Items").GetProperty("ProjectCapability");
                if (capabilities.ValueKind != JsonValueKind.Array ||
                    capabilities.EnumerateArray().Count(item => item.TryGetProperty("Identity", out JsonElement identity) &&
                        identity.GetString() == "RoslynComponent") != 1)
                    throw new InvalidDataException("Pinned SDK did not emit exactly one RoslynComponent project capability.");
            }
            if (useSdkRoslynForCompanionFalseProfile)
            {
                if (properties.GetProperty("UseSdkRoslynForCompanion").GetString() != "false")
                    throw new InvalidDataException("Pinned SDK did not evaluate UseSdkRoslynForCompanion to the required false profile.");
                JsonElement assemblyMetadata = output.RootElement.GetProperty("Items").GetProperty("AssemblyMetadata");
                if (assemblyMetadata.ValueKind != JsonValueKind.Array || assemblyMetadata.GetArrayLength() != 0)
                    throw new InvalidDataException("The complementary SDK Roslyn AssemblyMetadata group was not proven inactive.");
            }
            if (allowApprovedDirectoryBuildImports)
            {
                string objRoot = obj + Path.DirectorySeparatorChar;
                string binRoot = bin + Path.DirectorySeparatorChar;
                foreach ((string name, string expected) in new[]
                {
                    ("BaseIntermediateOutputPath", objRoot),
                    ("MSBuildProjectExtensionsPath", projectExtensionsRoot + Path.DirectorySeparatorChar),
                    ("BaseOutputPath", binRoot), ("OutputPath", binRoot)
                })
                    if (properties.GetProperty(name).GetString() != expected)
                        throw new InvalidDataException("Approved imported build effects escaped the isolated evaluator through " + name + ".");
            }
            JsonElement compile = output.RootElement.GetProperty("Items").GetProperty("Compile");
            if (compile.ValueKind != JsonValueKind.Array || compile.GetArrayLength() is < 1 or > 2048)
                throw new InvalidDataException("Pinned SDK evaluated Compile item count outside limits.");
            (string Path, string DefiningProject)[] compileRows = compile.EnumerateArray().Select(item =>
            {
                string path = Path.GetFullPath(item.GetProperty("FullPath").GetString() ??
                    throw new InvalidDataException("SDK Compile item has no full path."));
                string definingProject = item.TryGetProperty("DefiningProjectFullPath", out JsonElement defining) &&
                    defining.GetString() is { Length: > 0 } definingPath
                    ? Path.GetFullPath(definingPath) : "";
                return (Path: path, DefiningProject: definingProject);
            }).ToArray();
            string[] actualCompile = compileRows.Select(row => row.Path).ToArray();
            StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            actualCompile = actualCompile.Order(pathComparer).ToArray();
            if (actualCompile.Distinct(pathComparer).Count() != actualCompile.Length)
                throw new InvalidDataException("Pinned SDK evaluated duplicate Compile paths.");
            bool IsUnder(string root, string path)
            {
                string relative = Path.GetRelativePath(root, path);
                return !Path.IsPathRooted(relative) && relative != ".." &&
                    !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            }
            string assemblyInfoPath = Path.GetFullPath(properties.GetProperty("GeneratedAssemblyInfoFile").GetString() ??
                throw new InvalidDataException("Pinned SDK has no generated AssemblyInfo path."));
            string targetFrameworkAttributePath = Path.GetFullPath(properties.GetProperty("TargetFrameworkMonikerAssemblyAttributesPath").GetString() ??
                throw new InvalidDataException("Pinned SDK has no target-framework attribute path."));
            string globalUsingsPath = Path.GetFullPath(properties.GetProperty("GeneratedGlobalUsingsFile").GetString() ??
                throw new InvalidDataException("Pinned SDK has no generated global-usings path."));
            string sdkTargetsDirectory = Path.Combine(sdkDirectory, "Sdks", "Microsoft.NET.Sdk", "targets");
            string assemblyInfoTarget = Path.Combine(sdkTargetsDirectory, "Microsoft.NET.GenerateAssemblyInfo.targets");
            string frameworkAttributeTarget = Path.Combine(sdkDirectory, "Microsoft.Common.CurrentVersion.targets");
            string globalUsingsTarget = Path.Combine(sdkTargetsDirectory, "Microsoft.NET.GenerateGlobalUsings.targets");
            List<(string Path, string Target)> generatedRows = new List<(string Path, string Target)>();
            List<string> ordinaryRows = [];
            foreach ((string path, string definingProject) in compileRows)
            {
                if (!IsUnder(obj, path))
                {
                    if (IsUnder(evaluationRoot, path))
                        throw new InvalidDataException("Pinned SDK evaluation emitted a Compile input outside its isolated intermediate directory.");
                    ordinaryRows.Add(path);
                    continue;
                }
                string target = path.Equals(assemblyInfoPath, PathComparison)
                    ? assemblyInfoTarget : path.Equals(targetFrameworkAttributePath, PathComparison)
                        ? frameworkAttributeTarget : path.Equals(globalUsingsPath, PathComparison)
                            ? globalUsingsTarget : "";
                if (target.Length == 0 || !definingProject.Equals(Path.GetFullPath(target), PathComparison))
                    throw new InvalidDataException("Only known pinned SDK-generated Compile sources are accepted from isolated intermediates.");
                generatedRows.Add((path, target));
            }
            string[] ordinaryCompile = ordinaryRows.Order(pathComparer).ToArray();
            if (actualCompile.Any(path => !IsUnder(obj, path) && IsUnder(evaluationRoot, path)))
                throw new InvalidDataException("Pinned SDK evaluation emitted a Compile input outside its isolated intermediate directory.");
            if (expectedCompileFiles is not null &&
                (ordinaryCompile.Length != expectedCompileFiles.Count ||
                 !ordinaryCompile.ToHashSet(pathComparer).SetEquals(expectedCompileFiles)))
                throw new InvalidDataException("Pinned SDK Compile items differ from the statically allowlisted explicit files.");

            List<CSharpHlsMsBuildGeneratedCompileSourceV1> generatedCompile = [];
            long generatedBytes = 0;
            foreach ((string generatedPath, _) in generatedRows)
            {
                EnsureNoReparse(generatedPath);
                string relative = Path.GetRelativePath(obj, generatedPath).Replace('\\', '/');
                if (Path.GetExtension(relative) != ".cs" || relative.Split('/').Any(part =>
                        part is "" or "." or ".." || part.Any(char.IsControl)))
                    throw new InvalidDataException("Pinned SDK emitted an invalid generated Compile path: " + relative);
                FileInfo info = new(generatedPath);
                if (!info.Exists || info.Length is < 1 or > 2 * 1024 * 1024)
                    throw new InvalidDataException("Pinned SDK generated Compile source is missing, empty or oversized: " + relative);
                // Bound the actual read as well as the preliminary file metadata.
                // ReadAllBytes can allocate for a file that grew after the stat.
                using FileStream generatedStream = new(generatedPath, FileMode.Open, FileAccess.Read,
                    FileShare.Read, 65536, FileOptions.SequentialScan);
                long generatedLength = generatedStream.Length;
                if (generatedLength != info.Length || generatedLength is < 1 or > 2 * 1024 * 1024 ||
                    generatedBytes + generatedLength > 16 * 1024 * 1024)
                    throw new InvalidDataException("Pinned SDK generated source changed or exceeded its byte limit: " + relative);
                byte[] generated = new byte[(int)generatedLength];
                generatedStream.ReadExactly(generated);
                if (generatedStream.ReadByte() != -1 || generatedStream.Length != generatedLength)
                    throw new InvalidDataException("Pinned SDK generated source changed during capture: " + relative);
                generatedBytes += generated.Length;
                if (generated.Length != info.Length || generatedBytes > 16 * 1024 * 1024)
                    throw new InvalidDataException("Pinned SDK generated sources changed or exceeded their aggregate byte limit.");
                _ = new System.Text.UTF8Encoding(false, true).GetString(generated);
                generatedCompile.Add(new("sdk-generated/" + relative,
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(generated)).ToLowerInvariant(),
                    Convert.ToBase64String(generated)));
            }

            string[] ReadPaths(string itemName, int maxCount, IReadOnlyList<string>? expected, bool preserveOrder = false)
            {
                JsonElement item = output.RootElement.GetProperty("Items").GetProperty(itemName);
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() > maxCount)
                    throw new InvalidDataException("Pinned SDK " + itemName + " item count is outside limits.");
                if (itemName == "ReferencePath")
                    foreach (JsonElement row in item.EnumerateArray())
                        ValidateReferencePathMetadata(row);
                string[] paths = item.EnumerateArray().Select(row => Path.GetFullPath(row.GetProperty("FullPath").GetString() ??
                    throw new InvalidDataException("SDK " + itemName + " item has no full path."))).ToArray();
                if (paths.Distinct(pathComparer).Count() != paths.Length)
                    throw new InvalidDataException("Pinned SDK evaluated duplicate " + itemName + " paths.");
                string[] ordered = paths.Order(pathComparer).ToArray();
                if (expected is not null && !ordered.SequenceEqual(expected.Select(Path.GetFullPath).Order(pathComparer), pathComparer))
                    throw new InvalidDataException("Pinned SDK " + itemName + " items differ from the statically allowlisted explicit files.");
                return preserveOrder ? paths : ordered;
            }
            string[] analyzerFiles = ReadPaths("Analyzer", 256, expectedAnalyzerFiles, preserveOrder: true);
            string[] targetResolvedAnalyzerFiles = queryTargetResolvedAnalyzers
                ? ReadPaths("ResolvedAnalyzers", 256, null)
                : [];
            string[] additionalFiles = ReadPaths("AdditionalFiles", 2048, expectedAdditionalFiles, preserveOrder: true);
            string[] analyzerConfigFiles = ReadPaths("EditorConfigFiles", 256, expectedAnalyzerConfigFiles, preserveOrder: true);
            string[] embeddedFiles = ReadPaths("EmbeddedFiles", 256, expectedEmbeddedFiles, preserveOrder: true);
            string[] embeddedResourceFiles = ReadPaths("EmbeddedResource", 256, null, preserveOrder: true);
            string[] noneFiles = allowApprovedDirectoryBuildImports ? ReadPaths("None", 8192, null) : [];
            static bool ArtifactPath(string path) => Path.GetFullPath(path).Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
                .Contains(".artifacts", OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            if (allowApprovedDirectoryBuildImports && (actualCompile.Any(ArtifactPath) || noneFiles.Any(ArtifactPath)))
                throw new InvalidDataException("Approved Directory.Build.targets/props did not remove all modeled .artifacts Compile/None items.");

            string defineConstants = properties.GetProperty("DefineConstants").GetString() ?? "";
            string[] defines = defineConstants.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if (defines.Any(value => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(value)))
                throw new InvalidDataException("Pinned SDK evaluated a non-identifier preprocessor symbol.");
            Dictionary<string, string?> evaluatedProperties = QueriedProperties.ToDictionary(name => name,
                name => properties.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() : null, StringComparer.Ordinal);
            string[] metadataReferenceFiles = queryMetadataReferences
                ? ReadPaths("ReferencePath", 2048, null)
                : [];
            if (queryMetadataReferences && metadataReferenceFiles.Length is < 1 or > 2048)
                throw new InvalidDataException("Pinned SDK ReferencePath item count is outside limits.");
            CSharpHlsMsBuildProjectReferenceV1[] projectReferences = [];
            if (queryProjectReferences)
            {
                JsonElement projectReferenceItems = output.RootElement.GetProperty("Items")
                    .GetProperty("_MSBuildProjectReferenceExistent");
                if (projectReferenceItems.ValueKind != JsonValueKind.Array || projectReferenceItems.GetArrayLength() > 64)
                    throw new InvalidDataException("Pinned SDK ProjectReference item count is outside limits.");
            string Metadata(JsonElement row, string name) => row.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
            string[] CanonicalPropertyNames(string raw, string name)
            {
                raw = raw.Trim();
                string[] values = raw.Length == 0 ? [] : raw.Split(';', StringSplitOptions.TrimEntries);
                if (values.Any(value => value.Length is 0 or > 128 ||
                        !(value[0] is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_') ||
                        value.Any(character => !(character is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))) ||
                    values.Distinct(StringComparer.OrdinalIgnoreCase).Count() != values.Length || values.Length > 32)
                    throw new InvalidDataException("Pinned SDK ProjectReference " + name + " metadata is malformed or exceeds bounds.");
                return values.Order(StringComparer.Ordinal).ToArray();
            }
            string sdkGlobalPropertiesToRemove = properties.TryGetProperty(
                "_GlobalPropertiesToRemoveFromProjectReferences", out JsonElement sdkRemoveProperties) &&
                sdkRemoveProperties.ValueKind == JsonValueKind.String ? sdkRemoveProperties.GetString() ?? "" : "";
            string[] sdkGlobalPropertyNames = CanonicalPropertyNames(sdkGlobalPropertiesToRemove,
                "_GlobalPropertiesToRemoveFromProjectReferences");
            projectReferences = projectReferenceItems.EnumerateArray().Select(row =>
            {
                string fullPath = Path.GetFullPath(row.GetProperty("FullPath").GetString() ??
                    throw new InvalidDataException("Pinned SDK ProjectReference item has no full path."));
                string setTargetFramework = Metadata(row, "SetTargetFramework");
                string nearestTargetFramework = Metadata(row, "NearestTargetFramework");
                string setConfiguration = Metadata(row, "SetConfiguration");
                string undefineProperties = Metadata(row, "UndefineProperties");
                string hasSingleTargetFrameworkText = Metadata(row, "HasSingleTargetFramework");
                string platform = Metadata(row, "Platform");
                if (setTargetFramework.Length > 512 || nearestTargetFramework.Length > 64 ||
                    setConfiguration.Length > 512 || undefineProperties.Length > 2048 || platform.Length > 64 ||
                    hasSingleTargetFrameworkText is not ("" or "true" or "false"))
                    throw new InvalidDataException("Pinned SDK ProjectReference target-selection metadata is malformed.");
                return new CSharpHlsMsBuildProjectReferenceV1(fullPath, setTargetFramework,
                    nearestTargetFramework, setConfiguration, undefineProperties,
                    hasSingleTargetFrameworkText == "true", platform,
                    CanonicalPropertyNames(Metadata(row, "GlobalPropertiesToRemove"), "GlobalPropertiesToRemove"),
                    sdkGlobalPropertyNames);
            }).OrderBy(row => row.FullPath, pathComparer).ToArray();
            if (projectReferences.Select(row => row.FullPath).Distinct(pathComparer).Count() != projectReferences.Length)
                throw new InvalidDataException("Pinned SDK evaluated duplicate ProjectReference paths.");
            }
            return new(ordinaryCompile, analyzerFiles, additionalFiles, analyzerConfigFiles, embeddedFiles, defines, noneFiles,
                generatedCompile.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(), embeddedResourceFiles,
                evaluatedProperties, projectReferences, metadataReferenceFiles, targetResolvedAnalyzerFiles);
        }
        finally
        {
            EnsureNoReparse(evaluationRoot);
            Directory.Delete(evaluationRoot, recursive: true);
        }
    }

    internal static void ValidateReferencePathMetadata(JsonElement row)
    {
        static string? OptionalMetadata(JsonElement item, string name)
        {
            if (!item.TryGetProperty(name, out JsonElement value)) return null;
            if (value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("SDK ReferencePath metadata has an unsupported value kind: " + name);
            return value.GetString();
        }

        string? aliases = OptionalMetadata(row, "Aliases");
        string? embedInteropTypes = OptionalMetadata(row, "EmbedInteropTypes");
        // These are the only ReferencePath metadata values that alter the
        // Roslyn MetadataReference construction. The canonical frontend uses
        // the default global alias and does not embed interop types.
        if (aliases is not (null or "global") || embedInteropTypes is not (null or "false"))
            throw new InvalidDataException("SDK ReferencePath metadata changes Roslyn alias or interop-reference semantics.");
    }

    private static void SetEnvironment(ProcessStartInfo info, string name, string value) => info.Environment[name] = value;

    private static void EnsureNoReparse(string path)
    {
        AppContainerPathBoundaryV1.EnsureNoReparse(path,
            "Reparse point in isolated MSBuild evaluation path");
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
