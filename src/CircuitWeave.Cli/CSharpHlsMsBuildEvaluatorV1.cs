using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsMsBuildEvaluationV1(
    IReadOnlyList<string> CompileFiles, IReadOnlyList<string> AdditionalFiles,
    IReadOnlyList<string> AnalyzerConfigFiles, IReadOnlyList<string> EmbeddedFiles,
    IReadOnlyList<string> Defines);

/// <summary>
/// Runs only the pinned SDK's PrepareForBuild target for a project that has already
/// passed the strict static project allowlist. No project-defined imports, conditions,
/// targets, analyzers, generators, packages or project references reach this process.
/// </summary>
internal static class CSharpHlsMsBuildEvaluatorV1
{
    private const int MaxOutputChars = 16 * 1024 * 1024;
    private static readonly string[] QueriedProperties =
    [
        "TargetFramework", "Configuration", "DefineConstants", "AssemblyName", "LangVersion",
        "EnableDefaultCompileItems", "ImplicitUsings", "Nullable", "OutputType",
        "GenerateAssemblyInfo", "GenerateTargetFrameworkAttribute", "AllowUnsafeBlocks", "CheckForOverflowUnderflow"
    ];

    public static string DotnetRoot => new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent?.Parent?.FullName
        ?? throw new InvalidDataException("Cannot resolve the runtime's dotnet root.");

    public static CSharpHlsMsBuildEvaluationV1 Evaluate(string projectPath, string targetFramework,
        string configuration, string pinnedSdkVersion, IReadOnlyList<string>? expectedCompileFiles,
        IReadOnlyList<string>? expectedAdditionalFiles, IReadOnlyList<string>? expectedAnalyzerConfigFiles,
        IReadOnlyList<string>? expectedEmbeddedFiles,
        IReadOnlyDictionary<string, string> expectedProperties)
    {
        string runtimeRoot = DotnetRoot;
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
            start.ArgumentList.Add("-target:PrepareForBuild");
            start.ArgumentList.Add("-property:TargetFramework=" + targetFramework);
            start.ArgumentList.Add("-property:Configuration=" + configuration);
            start.ArgumentList.Add("-property:BaseIntermediateOutputPath=" + obj + Path.DirectorySeparatorChar);
            start.ArgumentList.Add("-property:MSBuildProjectExtensionsPath=" + obj + Path.DirectorySeparatorChar);
            start.ArgumentList.Add("-property:BaseOutputPath=" + bin + Path.DirectorySeparatorChar);
            start.ArgumentList.Add("-property:ImportDirectoryBuildProps=false");
            start.ArgumentList.Add("-property:ImportDirectoryBuildTargets=false");
            foreach (string extensionPoint in new[]
            {
                "CustomBeforeMicrosoftCommonProps", "CustomAfterMicrosoftCommonProps",
                "CustomBeforeMicrosoftCommonTargets", "CustomAfterMicrosoftCommonTargets",
                "CustomBeforeMicrosoftCSharpTargets", "CustomAfterMicrosoftCSharpTargets",
                "CustomBeforeMicrosoftCommonCrossTargetingTargets", "CustomAfterMicrosoftCommonCrossTargetingTargets"
            })
                start.ArgumentList.Add("-property:" + extensionPoint + "=");
            start.ArgumentList.Add("-getProperty:" + string.Join(',', QueriedProperties));
            start.ArgumentList.Add("-getItem:Compile,AdditionalFiles,EditorConfigFiles,EmbeddedFiles");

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
            JsonElement compile = output.RootElement.GetProperty("Items").GetProperty("Compile");
            if (compile.ValueKind != JsonValueKind.Array || compile.GetArrayLength() is < 1 or > 2048)
                throw new InvalidDataException("Pinned SDK evaluated Compile item count outside limits.");
            string[] actualCompile = compile.EnumerateArray().Select(item =>
                    Path.GetFullPath(item.GetProperty("FullPath").GetString() ??
                        throw new InvalidDataException("SDK Compile item has no full path.")))
                .ToArray();
            StringComparer pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            actualCompile = actualCompile.Order(pathComparer).ToArray();
            if (actualCompile.Distinct(pathComparer).Count() != actualCompile.Length)
                throw new InvalidDataException("Pinned SDK evaluated duplicate Compile paths.");
            if (expectedCompileFiles is not null && !actualCompile.SequenceEqual(expectedCompileFiles.Order(pathComparer), pathComparer))
                throw new InvalidDataException("Pinned SDK Compile items differ from the statically allowlisted explicit files.");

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
            string[] additionalFiles = ReadPaths("AdditionalFiles", 2048, expectedAdditionalFiles);
            string[] analyzerConfigFiles = ReadPaths("EditorConfigFiles", 256, expectedAnalyzerConfigFiles);
            string[] embeddedFiles = ReadPaths("EmbeddedFiles", 256, expectedEmbeddedFiles);

            string defineConstants = properties.GetProperty("DefineConstants").GetString() ?? "";
            string[] defines = defineConstants.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if (defines.Any(value => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(value)))
                throw new InvalidDataException("Pinned SDK evaluated a non-identifier preprocessor symbol.");
            return new(actualCompile, additionalFiles, analyzerConfigFiles, embeddedFiles, defines);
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
}
