using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsMsBuildEvaluationV1(
    IReadOnlyList<string> CompileFiles, IReadOnlyList<string> AnalyzerFiles, IReadOnlyList<string> AdditionalFiles,
    IReadOnlyList<string> AnalyzerConfigFiles, IReadOnlyList<string> EmbeddedFiles,
    IReadOnlyList<string> Defines, IReadOnlyList<string> NoneFiles,
    IReadOnlyList<CSharpHlsMsBuildGeneratedCompileSourceV1> GeneratedCompileSources,
    IReadOnlyList<string> EmbeddedResourceFiles,
    IReadOnlyDictionary<string, string?> EvaluatedProperties);
internal sealed record CSharpHlsMsBuildGeneratedCompileSourceV1(string Path, string Sha256, string Base64);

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
        "MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion"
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
        bool useSdkRoslynForCompanionFalseProfile = false)
    {
        string runtimeRoot = string.IsNullOrWhiteSpace(pinnedDotnetRoot)
            ? DotnetRoot : Path.GetFullPath(pinnedDotnetRoot);
        if (!Path.IsPathFullyQualified(runtimeRoot) || !Directory.Exists(runtimeRoot))
            throw new InvalidDataException("Pinned .NET SDK root must be an existing absolute directory.");
        string dotnetHost = Path.Combine(runtimeRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        string sdkDirectory = Path.Combine(runtimeRoot, "sdk", pinnedSdkVersion);
        string msbuildDll = Path.Combine(sdkDirectory, "MSBuild.dll");
        if (!File.Exists(dotnetHost) || !File.Exists(msbuildDll) || !Directory.Exists(Path.Combine(sdkDirectory, "Sdks")))
            throw new InvalidDataException("Pinned .NET SDK/MSBuild is not installed beside the active runtime: " + pinnedSdkVersion);

        string evaluationRoot = Path.Combine(Path.GetTempPath(), "cw-hls-msbuild-evaluation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(evaluationRoot);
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
            start.ArgumentList.Add("-target:PrepareForBuild;GenerateAssemblyInfo;GenerateTargetFrameworkMonikerAttribute;GenerateGlobalUsings");
            start.ArgumentList.Add("-property:TargetFramework=" + targetFramework);
            start.ArgumentList.Add("-property:Configuration=" + configuration);
            if (useSdkRoslynForCompanionFalseProfile)
                start.ArgumentList.Add("-property:UseSdkRoslynForCompanion=false");
            start.ArgumentList.Add("-property:BaseIntermediateOutputPath=" + obj + Path.DirectorySeparatorChar);
            start.ArgumentList.Add("-property:MSBuildProjectExtensionsPath=" + obj + Path.DirectorySeparatorChar);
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
            string queriedItems = allowApprovedDirectoryBuildImports
                ? "-getItem:Compile,Analyzer,AdditionalFiles,EditorConfigFiles,EmbeddedFiles,EmbeddedResource,None"
                : "-getItem:Compile,Analyzer,AdditionalFiles,EditorConfigFiles,EmbeddedFiles,EmbeddedResource";
            if (useSdkRoslynForCompanionFalseProfile) queriedItems += ",AssemblyMetadata";
            bool validateRoslynComponent = expectedProperties.TryGetValue("IsRoslynComponent", out string? roslynComponentValue);
            if (validateRoslynComponent)
            {
                if (roslynComponentValue != "true")
                    throw new InvalidDataException("The pinned Roslyn component profile requires literal IsRoslynComponent=true.");
                queriedItems += ",ProjectCapability";
            }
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
                throw new InvalidDataException("Pinned SDK evaluation refused project: " +
                    (stderr.Length <= 2048 ? stderr : stderr[..2048]));

            using JsonDocument output = JsonDocument.Parse(stdout, new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement properties = output.RootElement.GetProperty("Properties");
            foreach ((string name, string expected) in expectedProperties)
                if (properties.GetProperty(name).GetString() != expected)
                    throw new InvalidDataException("Pinned SDK evaluated an unexpected property: " + name);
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
                    ("BaseIntermediateOutputPath", objRoot), ("MSBuildProjectExtensionsPath", objRoot),
                    ("BaseOutputPath", binRoot), ("OutputPath", binRoot)
                })
                    if (properties.GetProperty(name).GetString() != expected)
                        throw new InvalidDataException("Approved imported build effects escaped the isolated evaluator through " + name + ".");
            }
            JsonElement compile = output.RootElement.GetProperty("Items").GetProperty("Compile");
            if (compile.ValueKind != JsonValueKind.Array || compile.GetArrayLength() is < 1 or > 2048)
                throw new InvalidDataException("Pinned SDK evaluated Compile item count outside limits.");
            var compileRows = compile.EnumerateArray().Select(item =>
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
            var generatedRows = new List<(string Path, string Target)>();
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
                byte[] generated = File.ReadAllBytes(generatedPath);
                generatedBytes += generated.Length;
                if (generated.Length != info.Length || generatedBytes > 16 * 1024 * 1024)
                    throw new InvalidDataException("Pinned SDK generated sources changed or exceeded their aggregate byte limit.");
                _ = new System.Text.UTF8Encoding(false, true).GetString(generated);
                generatedCompile.Add(new("sdk-generated/" + relative,
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(generated)).ToLowerInvariant(),
                    Convert.ToBase64String(generated)));
            }

            string[] ReadPaths(string itemName, int maxCount, IReadOnlyList<string>? expected)
            {
                JsonElement item = output.RootElement.GetProperty("Items").GetProperty(itemName);
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() > maxCount)
                    throw new InvalidDataException("Pinned SDK " + itemName + " item count is outside limits.");
                string[] paths = item.EnumerateArray().Select(row => Path.GetFullPath(row.GetProperty("FullPath").GetString() ??
                    throw new InvalidDataException("SDK " + itemName + " item has no full path."))).Order(pathComparer).ToArray();
                if (paths.Distinct(pathComparer).Count() != paths.Length)
                    throw new InvalidDataException("Pinned SDK evaluated duplicate " + itemName + " paths.");
                if (expected is not null && !paths.SequenceEqual(expected.Select(Path.GetFullPath).Order(pathComparer), pathComparer))
                    throw new InvalidDataException("Pinned SDK " + itemName + " items differ from the statically allowlisted explicit files.");
                return paths;
            }
            string[] analyzerFiles = ReadPaths("Analyzer", 256, expectedAnalyzerFiles);
            string[] additionalFiles = ReadPaths("AdditionalFiles", 2048, expectedAdditionalFiles);
            string[] analyzerConfigFiles = ReadPaths("EditorConfigFiles", 256, expectedAnalyzerConfigFiles);
            string[] embeddedFiles = ReadPaths("EmbeddedFiles", 256, expectedEmbeddedFiles);
            string[] embeddedResourceFiles = ReadPaths("EmbeddedResource", 256, null);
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
            return new(ordinaryCompile, analyzerFiles, additionalFiles, analyzerConfigFiles, embeddedFiles, defines, noneFiles,
                generatedCompile.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray(), embeddedResourceFiles,
                evaluatedProperties);
        }
        finally
        {
            EnsureNoReparse(evaluationRoot);
            Directory.Delete(evaluationRoot, recursive: true);
        }
    }

    private static void SetEnvironment(ProcessStartInfo info, string name, string value) => info.Environment[name] = value;

    private static void EnsureNoReparse(string path)
    {
        DirectoryInfo? current = new(Path.GetFullPath(path));
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse point in isolated MSBuild evaluation path: " + path);
            current = current.Parent;
        }
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
