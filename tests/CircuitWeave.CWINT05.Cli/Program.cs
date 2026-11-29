using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Contracts;
using CircuitWeave.Backend.Circt;
using CircuitWeave.RoslynSandbox;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

static void Check(bool passed, string message)
{
    if (!passed) throw new InvalidOperationException("CW-INT-05 integration: " + message);
}

static bool TryCreateLinkedDirectory(string link, string target)
{
    try
    {
        Directory.CreateSymbolicLink(link, target);
        return (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
    {
        if (!OperatingSystem.IsWindows()) return false;
        // Directory junctions do not require the symlink privilege on Windows.
        // Both paths are generated as fresh children of the OS temp directory.
        using System.Diagnostics.Process process = new()
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/d /c mklink /J \"" + link + "\" \"" + target + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        try
        {
            if (!process.Start() || !process.WaitForExit(5000) || process.ExitCode != 0) return false;
            return Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}

static byte[] BuildFixtureGeneratorImage()
{
    string source = "using Microsoft.CodeAnalysis; [Generator] public sealed class FixtureProjectGenerator : ISourceGenerator { public void Initialize(GeneratorInitializationContext context) { } public void Execute(GeneratorExecutionContext context) { } }";
    string[] trusted = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    Microsoft.CodeAnalysis.MetadataReference[] references = trusted.Append(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location)
        .Where(File.Exists).Distinct(StringComparer.Ordinal)
        .Select(path => (Microsoft.CodeAnalysis.MetadataReference)Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path)).ToArray();
    Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
        "Fixture.ProjectGenerator", [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)], references,
        new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
    using MemoryStream image = new();
    Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException("Fixture source generator image did not compile: " +
        string.Join("; ", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
    return image.ToArray();
}

// Not a fake IHardwareCompilationCoordinator or an all-PASS service:
// the actual production composition must always create the P08 concrete coordinator.
byte[] runtimeCorelib = File.ReadAllBytes(typeof(object).Assembly.Location);
using var host = ProductionCompilerComposition.Create(
    new PinnedGoldenRoslynInputs("test-only-unqualified-source"u8.ToArray(), runtimeCorelib));
Check(host.Coordinator.GetType() == typeof(HardwareCompilationCoordinator),
    "production root must resolve the existing concrete coordinator");
Check(host.SessionFactory.GetType() == typeof(HardwareBuildSessionFactory),
    "production root must use the owned session factory");

var malformed = new HardwareCompilationRequest(
    null!, null, null!, null!, null!, null!, "", null, null);
var candidate = await host.Coordinator.ResearchCandidateAsync(malformed);
Check(candidate.Status == HardwareCandidateStatus.Refused && candidate.CandidateRtl is null &&
    candidate.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.BindingDenied) &&
    candidate.Stages[(int)CompilationStage.BindingAuthorization].Status == CompilationStageStatus.Refused &&
    candidate.Stages.Skip(1).All(s => s.Status == CompilationStageStatus.NotRun),
    "missing independent source must not become a candidate");
var accepted = await host.Coordinator.CompileAsync(malformed);
Check(!accepted.Accepted && accepted.CandidateRtl is null &&
    accepted.Verification is null &&
    accepted.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.BindingDenied),
    "malformed input cannot become accepted, independently of the requested profile");

using var canceled = new CancellationTokenSource();
canceled.Cancel();
bool cancelled = false;
try { await host.Coordinator.ResearchCandidateAsync(malformed, canceled.Token); }
catch (OperationCanceledException) { cancelled = true; }
Check(cancelled, "cancellation must not produce a synthetic passed result");

Check(await CircuitWeave.Cli.Program.Main(["pipeline", "candidate"]) == 2,
    "CLI pipeline opt-in malformed command must be refused");
Check(await CircuitWeave.Cli.Program.Main(["pipeline", "accepted"]) == 2,
    "CLI accepted opt-in malformed command must be refused");
Check(await CircuitWeave.Cli.Program.Main(["bridge", "audit-csc-response"]) == 2,
    "Csc response preflight requires all external tool and input pins");
string requestPath = Path.Combine(Path.GetTempPath(), "cw-hls-request-" + Guid.NewGuid().ToString("N") + ".json");
try
{
    await File.WriteAllTextAsync(requestPath, "{}");
    Check(await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", requestPath,
        "--request-sha256", new string('a', 64)]) == 2,
        "C# HLS producer must refuse a request with a mismatched external SHA pin");
}
finally { File.Delete(requestPath); }
string positiveRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-positive-" + Guid.NewGuid().ToString("N") + ".json");
string publicationWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-publication-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(publicationWorkspace);
byte[] positiveSource = Encoding.UTF8.GetBytes("using CircuitWeave.Contracts; namespace HlsSmoke { public static class Logic { [HwClocked(\"clk\")] public static uint Tick(uint a) => a; [HwCombinational] public static uint Future([HwWidth(32)] uint a) => a; public static uint Add(uint a, uint b) => a <= b ? Helper.Add(a, b) : a; public static uint Subtract(uint a, uint b) => unchecked(a - b); public static uint NotEqual(uint a, uint b) => a != b ? a : b; public static uint Divide(uint a, uint b) => a / b; } [HwModule(\"FutureModule\")][HwIgnore(\"\")] public static class FutureType { [HwCombinational] public static uint Run(uint a) => a; [HwRegister(8)] public static int State; } }");
byte[] helperSource = Encoding.UTF8.GetBytes("#if NETCOREAPP1_0_OR_GREATER\nnamespace HlsSmoke { internal static class Helper { internal static uint Add(uint a, uint b) => unchecked(a + b); } }\n#else\n#error SDK compatibility defines were not captured exactly.\n#endif\n");
byte[] nonHardwareSource = [0xef, 0xbb, 0xbf, .. Encoding.UTF8.GetBytes("namespace HlsSmoke { [global::System.AttributeUsage(global::System.AttributeTargets.Class)] internal sealed class UiNoteAttribute : global::System.Attribute { } [UiNote] internal static class UiLabel { internal const string Value = \"source-only\"; } }")];
string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
string producerImageShaForTests = Sha("fixture-producer-image"u8.ToArray());
string producerSourceSnapshotShaForTests = Sha("fixture-producer-source-snapshot"u8.ToArray());
RoslynSandboxIsolationReceipt SandboxReceipt(RoslynGeneratorSandboxRequest request) => new(
    RoslynSandboxReceiptVerifier.ReceiptSchema, request.RequestDigest,
    request.Roslyn.Sha256, request.Runtime.Sha256, request.Driver.Sha256,
    "fixture-host", "fixture-kernel", true, true, true, true, true, true,
    true, true, true, true, true, true, true, true, true,
    request.Limits.MaxCpuQuotaMicros, request.Limits.MaxCpuPeriodMicros,
    request.Limits.MaxMemoryBytes, request.Limits.MaxProcesses,
    request.Limits.MaxWallTimeMilliseconds, 100, true, true, true)
{
    CgroupHierarchyComplete = true,
    CgroupHierarchySha256 = Sha("fixture-cgroup-hierarchy"u8.ToArray()),
    HostBudgetAttestationSha256 = Sha("fixture-host-budget"u8.ToArray()),
    EffectiveCpuQuotaMicros = request.Limits.MaxCpuQuotaMicros,
    EffectiveCpuPeriodMicros = request.Limits.MaxCpuPeriodMicros,
    EffectiveMemoryMaxBytes = request.Limits.MaxMemoryBytes,
    EffectivePidsMax = request.Limits.MaxProcesses,
    MemoryCurrentBytes = 100,
    MemoryOomKillEventsBefore = 0,
    MemoryOomKillEventsAfter = 0
};
string projectRoot = Path.Combine(Path.GetTempPath(), "cw-hls-sdk-project-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(projectRoot);
string projectPath = Path.Combine(projectRoot, "HlsSmoke.csproj");
Directory.CreateDirectory(Path.Combine(projectRoot, "lib"));
File.Copy(typeof(HwClockedAttribute).Assembly.Location,
    Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"));
await File.WriteAllBytesAsync(Path.Combine(projectRoot, "logic.cs"), positiveSource);
await File.WriteAllBytesAsync(Path.Combine(projectRoot, "helper.cs"), helperSource);
await File.WriteAllBytesAsync(Path.Combine(projectRoot, "other.cs"), nonHardwareSource);
await File.WriteAllTextAsync(projectPath, """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net11.0</TargetFramework>
        <LangVersion>15.0</LangVersion>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
        <ImplicitUsings>disable</ImplicitUsings>
        <Nullable>disable</Nullable>
        <OutputType>Library</OutputType>
        <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
        <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>
        <AllowUnsafeBlocks>false</AllowUnsafeBlocks>
        <AssemblyName>HlsSmoke</AssemblyName>
        <DefineConstants>HLS_SMOKE</DefineConstants>
      </PropertyGroup>
      <ItemGroup>
        <Compile Include="logic.cs" />
        <Compile Include="helper.cs" />
        <Compile Include="other.cs" />
        <AdditionalFiles Include="rules.txt" />
        <EmbeddedFiles Include="embedded.xml" />
      </ItemGroup>
      <ItemGroup>
        <Reference Include="CircuitWeave.Contracts">
          <HintPath>lib/CircuitWeave.Contracts.dll</HintPath>
        </Reference>
      </ItemGroup>
    </Project>
    """);
await File.WriteAllTextAsync(Path.Combine(projectRoot, "rules.txt"), "generator rule bytes");
await File.WriteAllTextAsync(Path.Combine(projectRoot, "embedded.xml"), "<embedded />");
await File.WriteAllTextAsync(Path.Combine(projectRoot, ".editorconfig"), "root = true\n");
string dotnetRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "..", "..", ".."));
string referencePack = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref", "11.0.0", "ref", "net11.0");
string referencePack10 = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref", "10.0.15", "ref", "net10.0");
string capturedProjectPath = Path.Combine(projectRoot, "capture.json");
TextWriter captureOutputOriginal = Console.Out;
using var captureOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int captureExit;
try
{
    Console.SetOut(captureOutput);
    captureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", projectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", capturedProjectPath, "--dotnet-root", dotnetRoot]);
}
finally { Console.SetOut(captureOutputOriginal); }
Check(captureExit == 0 && File.Exists(capturedProjectPath),
    "restricted SDK project capture must use an explicit pinned SDK root and produce a pinned snapshot for explicit Compile items");
string wrongDotnetRoot = Path.Combine(projectRoot, "wrong-dotnet-root");
Directory.CreateDirectory(wrongDotnetRoot);
string wrongDotnetCapturePath = Path.Combine(projectRoot, "wrong-dotnet-capture.json");
TextWriter wrongDotnetErrorOriginal = Console.Error;
using var wrongDotnetError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int wrongDotnetRootExit;
try
{
    Console.SetError(wrongDotnetError);
    wrongDotnetRootExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", projectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", wrongDotnetCapturePath, "--dotnet-root", wrongDotnetRoot]);
}
finally { Console.SetError(wrongDotnetErrorOriginal); }
Check(wrongDotnetRootExit == 2 && !File.Exists(wrongDotnetCapturePath) &&
      wrongDotnetError.ToString().Contains("matching pinned", StringComparison.Ordinal),
    "capture-project must refuse a pinned SDK root that does not contain the selected reference pack");
var captureReadOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
CSharpHlsProjectCaptureResultV1 projectCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(capturedProjectPath), captureReadOptions)!;
Check(projectCapture.SchemaVersion == CSharpHlsProjectCaptureV1.Schema &&
      projectCapture.Status == "CapturedSdkEvaluatedCompileItems" && projectCapture.Coverage == "ProjectEvaluated" &&
      projectCapture.TargetFramework == "net11.0" && projectCapture.Configuration == "Debug" &&
      projectCapture.ProjectSha256 == Sha(await File.ReadAllBytesAsync(projectPath)) &&
      projectCapture.Snapshot.TargetFramework == projectCapture.TargetFramework &&
      projectCapture.SdkVersion == CSharpHlsRequestReaderV2.BuildSdkVersion &&
      projectCapture.Snapshot.Sources.Count == 3 && projectCapture.Snapshot.MetadataReferences.Count > 100 &&
      projectCapture.Snapshot.Defines.Contains("HLS_SMOKE") && projectCapture.Snapshot.Defines.Contains("DEBUG") &&
      projectCapture.Snapshot.Defines.Contains("NET11_0_OR_GREATER") &&
      projectCapture.Snapshot.Defines.Contains("NETCOREAPP1_0_OR_GREATER") &&
      !projectCapture.Snapshot.Defines.Contains("TRACE") &&
      !projectCapture.Snapshot.Defines.Contains("NETCOREAPP11_0_OR_GREATER"),
    "pinned SDK evaluation must capture exact TFM/config, Compile bytes, ref pack and target defines as ProjectEvaluated");
Check(projectCapture.Snapshot.GeneratorInputs is { AdditionalFiles.Count: 1, AnalyzerConfigs.Count: 1, EmbeddedFiles.Count: 1 } inputs &&
      inputs.AdditionalFiles.Single() is { Path: "additional/rules.txt", Sha256: var additionalSha } &&
      additionalSha == Sha("generator rule bytes"u8.ToArray()) &&
      inputs.AnalyzerConfigs.Single() is { Path: "analyzer-configs/.editorconfig" } &&
      inputs.EmbeddedFiles.Single() is { Path: "embedded/embedded.xml" },
    "SDK-evaluated AdditionalFiles, editorconfig and embedded inputs must be separately byte/SHA captured");
byte[] localAnalyzerBytes = File.ReadAllBytes(typeof(HwClockedAttribute).Assembly.Location);
string localAnalyzerDirectory = Path.Combine(projectRoot, "local-analyzers");
Directory.CreateDirectory(localAnalyzerDirectory);
string localAnalyzerPath = Path.Combine(localAnalyzerDirectory, "Fixture.Analyzer.dll");
string localAnalyzerDependencyPath = Path.Combine(localAnalyzerDirectory, "Fixture.Dependency.dll");
await File.WriteAllBytesAsync(localAnalyzerPath, localAnalyzerBytes);
await File.WriteAllBytesAsync(localAnalyzerDependencyPath, localAnalyzerBytes);
string localAnalyzerProjectPath = Path.Combine(projectRoot, "LocalAnalyzer.csproj");
await File.WriteAllTextAsync(localAnalyzerProjectPath, (await File.ReadAllTextAsync(projectPath)).Replace(
    "</Project>", "  <ItemGroup><Analyzer Include=\"local-analyzers/Fixture.Analyzer.dll\" /></ItemGroup>\n</Project>", StringComparison.Ordinal));
string localAnalyzerCapturePath = Path.Combine(projectRoot, "local-analyzer-capture.json");
int localAnalyzerCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", localAnalyzerProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack, "--output", localAnalyzerCapturePath]);
Check(localAnalyzerCaptureExit == 0 && File.Exists(localAnalyzerCapturePath),
    "unconditional project-local Analyzer DLLs beneath the project root must be captured");
CSharpHlsProjectCaptureResultV1 localAnalyzerCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(localAnalyzerCapturePath), captureReadOptions)!;
Check(localAnalyzerCapture.Snapshot.GeneratorInputs?.Analyzers.Any(file =>
          file.Path == "analyzers/project/local-analyzers/Fixture.Analyzer.dll" && file.Sha256 == Sha(localAnalyzerBytes)) == true &&
      localAnalyzerCapture.Snapshot.GeneratorInputs?.AnalyzerDependencies?.Any(file =>
          file.Path == "analyzer-dependencies/project/local-analyzers/Fixture.Dependency.dll" && file.Sha256 == Sha(localAnalyzerBytes)) == true,
    "project-local analyzer and adjacent DLL must be pinned in separate analyzer/dependency roles");
string localAnalyzerOutsidePath = Path.Combine(Path.GetDirectoryName(projectRoot)!, "cw-hls-outside-analyzer.dll");
await File.WriteAllBytesAsync(localAnalyzerOutsidePath, localAnalyzerBytes);
string outsideAnalyzerProjectPath = Path.Combine(projectRoot, "OutsideAnalyzer.csproj");
await File.WriteAllTextAsync(outsideAnalyzerProjectPath, (await File.ReadAllTextAsync(projectPath)).Replace(
    "</Project>", "  <ItemGroup><Analyzer Include=\"../cw-hls-outside-analyzer.dll\" /></ItemGroup>\n</Project>", StringComparison.Ordinal));
string outsideAnalyzerCapturePath = Path.Combine(projectRoot, "outside-analyzer-capture.json");
TextWriter outsideAnalyzerErrorOriginal = Console.Error;
using var outsideAnalyzerError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int outsideAnalyzerCaptureExit;
try
{
    Console.SetError(outsideAnalyzerError);
    outsideAnalyzerCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", outsideAnalyzerProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack, "--output", outsideAnalyzerCapturePath]);
}
finally { Console.SetError(outsideAnalyzerErrorOriginal); }
Check(outsideAnalyzerCaptureExit == 2 && !File.Exists(outsideAnalyzerCapturePath) &&
      outsideAnalyzerError.ToString().Contains("Project Analyzer Include must resolve beneath the project root", StringComparison.Ordinal) &&
      outsideAnalyzerError.ToString().Contains("OutsideAnalyzer.csproj:", StringComparison.Ordinal),
    "project Analyzer DLLs outside the project root must fail at the project item location without a partial snapshot");
string outsideAdditional = Path.Combine(Path.GetDirectoryName(projectRoot)!, "cw-hls-external-rules.txt");
await File.WriteAllTextAsync(outsideAdditional, "outside");
string escapingAdditionalProject = Path.Combine(projectRoot, "EscapingAdditional.csproj");
await File.WriteAllTextAsync(escapingAdditionalProject, (await File.ReadAllTextAsync(projectPath))
    .Replace("<AdditionalFiles Include=\"rules.txt\" />", "<AdditionalFiles Include=\"../cw-hls-external-rules.txt\" />", StringComparison.Ordinal));
string escapingAdditionalOutput = Path.Combine(projectRoot, "escaping-additional.json");
int escapingAdditionalExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", escapingAdditionalProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack, "--output", escapingAdditionalOutput]);
Check(escapingAdditionalExit == 2 && !File.Exists(escapingAdditionalOutput),
    "SDK capture must refuse AdditionalFiles that escape the project root");
Check(!Directory.Exists(Path.Combine(projectRoot, "obj")) && !Directory.Exists(Path.Combine(projectRoot, "bin")),
    "isolated MSBuild evaluation must keep intermediate and output paths outside the captured project");
string globProjectPath = Path.Combine(projectRoot, "Glob.csproj");
await File.WriteAllTextAsync(globProjectPath, (await File.ReadAllTextAsync(projectPath)).Replace(
    "<Compile Include=\"logic.cs\" />", "<Compile Include=\"*.cs\" />", StringComparison.Ordinal));
int globCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", globProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", Path.Combine(projectRoot, "glob-capture.json")]);
Check(globCaptureExit == 2 && !File.Exists(Path.Combine(projectRoot, "glob-capture.json")),
    "restricted SDK capture must refuse wildcard Compile items without writing a partial snapshot");
string packageReferenceProjectPath = Path.Combine(projectRoot, "PackageReference.csproj");
await File.WriteAllTextAsync(packageReferenceProjectPath, (await File.ReadAllTextAsync(projectPath)).Replace(
    "</Project>", "  <ItemGroup><PackageReference Include=\"Example.Dependency\" Version=\"1.0.0\" /></ItemGroup>\n</Project>", StringComparison.Ordinal));
string packageCache = Path.Combine(projectRoot, "package-cache");
string packageDirectory = Path.Combine(packageCache, "example.dependency", "1.0.0");
Directory.CreateDirectory(packageDirectory);
string packageAssetPath = "lib/netstandard2.1/Example.Dependency.dll";
string packageAnalyzerPath = "analyzers/dotnet/cs/Fixture.Generator.dll";
string packageAnalyzerDependencyPath = "analyzers/dotnet/cs/Fixture.Helper.dll";
byte[] packageDll = File.ReadAllBytes(typeof(HwClockedAttribute).Assembly.Location);
string packageArchivePath = Path.Combine(packageDirectory, "example.dependency.1.0.0.nupkg");
using (var packageArchiveStream = File.Create(packageArchivePath))
using (var packageArchive = new System.IO.Compression.ZipArchive(packageArchiveStream,
    System.IO.Compression.ZipArchiveMode.Create))
{
    using (var packageEntryStream = packageArchive.CreateEntry(packageAssetPath).Open())
        await packageEntryStream.WriteAsync(packageDll);
    using (var analyzerEntryStream = packageArchive.CreateEntry(packageAnalyzerPath).Open())
        await analyzerEntryStream.WriteAsync(packageDll);
    using (var analyzerDependencyStream = packageArchive.CreateEntry(packageAnalyzerDependencyPath).Open())
        await analyzerDependencyStream.WriteAsync(packageDll);
}
byte[] packageArchiveBytes = await File.ReadAllBytesAsync(packageArchivePath);
string packageContentHash = Convert.ToBase64String(SHA512.HashData(packageArchiveBytes));
await File.WriteAllTextAsync(packageArchivePath + ".sha512", packageContentHash);
await File.WriteAllTextAsync(Path.Combine(packageDirectory, ".nupkg.metadata"),
    JsonSerializer.Serialize(new { version = 2, contentHash = packageContentHash, source = "local-test" }));
string assetsPath = Path.Combine(projectRoot, "obj", "project.assets.json");
Directory.CreateDirectory(Path.GetDirectoryName(assetsPath)!);
await File.WriteAllBytesAsync(assetsPath, JsonSerializer.SerializeToUtf8Bytes(new
{
    version = 3,
    targets = new Dictionary<string, object>
    {
        ["net11.0"] = new Dictionary<string, object>
        {
            ["Example.Dependency/1.0.0"] = new
            {
                type = "package",
                compile = new Dictionary<string, object> { [packageAssetPath] = new { } }
            }
        }
    },
    libraries = new Dictionary<string, object>
    {
        ["Example.Dependency/1.0.0"] = new
        {
            type = "package", path = "example.dependency/1.0.0", sha512 = packageContentHash
        }
    },
    project = new
    {
        restore = new { projectPath = packageReferenceProjectPath },
        frameworks = new Dictionary<string, object>
        {
            ["net11.0"] = new
            {
                dependencies = new Dictionary<string, object>
                {
                    ["Example.Dependency"] = new { target = "Package", version = "[1.0.0, )" }
                }
            }
        }
    },
    packageFolders = new Dictionary<string, object> { [packageCache + Path.DirectorySeparatorChar] = new { } }
}));
byte[] packageAssetsBaseline = await File.ReadAllBytesAsync(assetsPath);
string packageReferenceCapturePath = Path.Combine(projectRoot, "package-reference-capture.json");
int packageReferenceCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", packageReferenceProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", packageReferenceCapturePath]);
Check(packageReferenceCaptureExit == 0 && File.Exists(packageReferenceCapturePath),
    "exact-version PackageReference with matching pinned assets must capture successfully");
CSharpHlsProjectCaptureResultV1 packageReferenceCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(packageReferenceCapturePath), captureReadOptions)!;
Check(packageReferenceCapture.Snapshot.MetadataReferences.Any(reference =>
        reference.Path == "refs/packages/Example.Dependency/1.0.0/" + packageAssetPath &&
        Convert.FromBase64String(reference.Base64).SequenceEqual(packageDll) && reference.Sha256 == Sha(packageDll)),
    "NuGet compile DLL bytes and SHA must be captured from the archive under the package identity path");
JsonNode packageAssetsWithNoOpBuildMarker = JsonNode.Parse(packageAssetsBaseline)!;
packageAssetsWithNoOpBuildMarker["targets"]!["net11.0"]!["Example.Dependency/1.0.0"]!["build"] =
    JsonSerializer.SerializeToNode(new Dictionary<string, object> { ["buildTransitive/net10.0/_._"] = new { } });
await File.WriteAllBytesAsync(assetsPath, JsonSerializer.SerializeToUtf8Bytes(packageAssetsWithNoOpBuildMarker));
string noOpBuildMarkerCapturePath = Path.Combine(projectRoot, "package-no-op-build-marker-capture.json");
int noOpBuildMarkerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", packageReferenceProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", noOpBuildMarkerCapturePath]);
Check(noOpBuildMarkerExit == 0 && File.Exists(noOpBuildMarkerCapturePath),
    "empty NuGet _._ build markers must not be confused with executable build assets");
JsonNode packageAssetsWithBuildTarget = JsonNode.Parse(packageAssetsBaseline)!;
packageAssetsWithBuildTarget["targets"]!["net11.0"]!["Example.Dependency/1.0.0"]!["build"] =
    JsonSerializer.SerializeToNode(new Dictionary<string, object> { ["buildTransitive/net10.0/Example.targets"] = new { } });
await File.WriteAllBytesAsync(assetsPath, JsonSerializer.SerializeToUtf8Bytes(packageAssetsWithBuildTarget));
string buildTargetCapturePath = Path.Combine(projectRoot, "package-build-target-capture.json");
int buildTargetExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", packageReferenceProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", buildTargetCapturePath]);
Check(buildTargetExit == 2 && !File.Exists(buildTargetCapturePath),
    "selected NuGet build targets must still fail closed");
await File.WriteAllBytesAsync(assetsPath, packageAssetsBaseline);
JsonNode packageAssetsWithAnalyzer = JsonNode.Parse(await File.ReadAllBytesAsync(assetsPath))!;
packageAssetsWithAnalyzer["targets"]!["net11.0"]!["Example.Dependency/1.0.0"]!["analyzers"] =
    JsonSerializer.SerializeToNode(new Dictionary<string, object> { [packageAnalyzerPath] = new { } });
await File.WriteAllBytesAsync(assetsPath, JsonSerializer.SerializeToUtf8Bytes(packageAssetsWithAnalyzer));
string packageAnalyzerCapturePath = Path.Combine(projectRoot, "package-analyzer-capture.json");
int packageAnalyzerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", packageReferenceProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", packageAnalyzerCapturePath]);
Check(packageAnalyzerExit == 0 && File.Exists(packageAnalyzerCapturePath),
    "NuGet analyzer DLL bytes must be captured independently from metadata references");
CSharpHlsProjectCaptureResultV1 packageAnalyzerCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(packageAnalyzerCapturePath), captureReadOptions)!;
CSharpHlsGeneratorInputCaptureV1 packageAnalyzerInputs = packageAnalyzerCapture.Snapshot.GeneratorInputs ??
    throw new InvalidOperationException("Package analyzer capture omitted generator inputs.");
Check(packageAnalyzerInputs.Analyzers.SingleOrDefault(row =>
          row.Path == "analyzers/packages/Example.Dependency/1.0.0/" + packageAnalyzerPath) is { } capturedAnalyzer &&
      capturedAnalyzer.Path == "analyzers/packages/Example.Dependency/1.0.0/" + packageAnalyzerPath &&
      capturedAnalyzer.Sha256 == Sha(packageDll) && Convert.FromBase64String(capturedAnalyzer.Base64).SequenceEqual(packageDll) &&
      packageAnalyzerCapture.Snapshot.MetadataReferences.All(reference => !reference.Path.StartsWith("analyzers/", StringComparison.Ordinal)),
    "selected NuGet analyzer bytes and package identity must be pinned in a separate generator-input category");
Check(packageAnalyzerInputs.AnalyzerDependencies is { Count: > 0 } &&
      packageAnalyzerInputs.AnalyzerDependencies.Any(row => row.Path == "analyzer-dependencies/packages/Example.Dependency/1.0.0/" + packageAnalyzerDependencyPath &&
          row.Sha256 == Sha(packageDll) && Convert.FromBase64String(row.Base64).SequenceEqual(packageDll)),
    "unselected sibling analyzer DLLs must be captured separately as dependency-only inputs");
bool rejectedAnalyzerDependencyRole = false;
try
{
    _ = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(packageAnalyzerInputs with
    {
        AnalyzerDependencies = [packageAnalyzerInputs.AnalyzerDependencies![0] with { Path = "analyzers/looks-like-generator.dll" }]
    });
}
catch (InvalidDataException) { rejectedAnalyzerDependencyRole = true; }
Check(rejectedAnalyzerDependencyRole,
    "generator-inputs/v2 must reject analyzer dependencies placed in the executable analyzer role");
string loadedRoslynRoot = Path.GetDirectoryName(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location)!;
var generatorHostPins = new CSharpHlsGeneratorSandboxHostPinsV1(
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.HostPinsSchema,
    new("roslyn", RoslynSandboxComponentPins.ComputeRoslynAssembliesSha256(loadedRoslynRoot)), new("runtime", Sha("runtime-pin"u8.ToArray())),
    new("driver", Sha("driver-pin"u8.ToArray())),
    new(50_000, 100_000, 1L << 30, 64, 30_000, 128, 16L << 20, 4L << 20));
byte[] generatorPinsBytes = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.SerializeHostPinsCanonical(generatorHostPins);
string generatorPinsPath = Path.Combine(projectRoot, "generator-host-pins.json");
await File.WriteAllBytesAsync(generatorPinsPath, generatorPinsBytes);
string generatorRequestPath = Path.Combine(projectRoot, "generator-request.json");
byte[] packageAnalyzerCaptureBytes = await File.ReadAllBytesAsync(packageAnalyzerCapturePath);
TextWriter generatorRequestOutputOriginal = Console.Out;
using var generatorRequestOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int generatorRequestExit;
try
{
    Console.SetOut(generatorRequestOutput);
    generatorRequestExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "generator-request",
        "--capture", packageAnalyzerCapturePath, "--capture-sha256", Sha(packageAnalyzerCaptureBytes),
        "--pins", generatorPinsPath, "--output", generatorRequestPath]);
}
finally { Console.SetOut(generatorRequestOutputOriginal); }
Check(generatorRequestExit == 0 && File.Exists(generatorRequestPath),
    "generator-request CLI must create the request before the handoff round-trip is read: " + generatorRequestOutput);
byte[] frozenGeneratorRequestBytes = await File.ReadAllBytesAsync(generatorRequestPath);
RoslynGeneratorSandboxRequest frozenGeneratorRequest = RoslynGeneratorSandboxRequestJsonV2.Read(
    frozenGeneratorRequestBytes, Sha(frozenGeneratorRequestBytes));
using JsonDocument generatorRequestReceipt = JsonDocument.Parse(generatorRequestOutput.ToString());
string? observedInputSnapshotSha = generatorRequestReceipt.RootElement.TryGetProperty("inputSnapshotSha256", out JsonElement inputSnapshotElement)
    ? inputSnapshotElement.GetString() : null;
Check(observedInputSnapshotSha is { Length: 64 } && observedInputSnapshotSha.All(Uri.IsHexDigit),
    "generator-request receipt must expose the exact pre-generator input snapshot SHA for generator-observe");
Check(generatorRequestExit == 0 && generatorRequestReceipt.RootElement.GetProperty("execution").GetString() == "NotRun" &&
      frozenGeneratorRequest.Analyzers.Length == packageAnalyzerInputs.Analyzers.Count &&
      frozenGeneratorRequest.Sources.Length == packageAnalyzerCapture.Snapshot.Sources.Count &&
      frozenGeneratorRequest.References.Length == packageAnalyzerCapture.Snapshot.MetadataReferences.Count &&
      JsonDocument.Parse(frozenGeneratorRequest.Profile.Bytes).RootElement.GetProperty("optimizationLevel").GetString() == "debug" &&
      frozenGeneratorRequest.AdditionalFiles.Length == packageAnalyzerInputs.AdditionalFiles.Count &&
      frozenGeneratorRequest.AnalyzerConfigs.Length == packageAnalyzerInputs.AnalyzerConfigs.Count &&
      frozenGeneratorRequest.EmbeddedFiles.Length == packageAnalyzerInputs.EmbeddedFiles.Count &&
      frozenGeneratorRequest.AnalyzerDependencies.Length == packageAnalyzerCapture.Snapshot.MetadataReferences.Count(reference =>
          reference.Path.StartsWith("refs/packages/", StringComparison.Ordinal)) +
          packageAnalyzerInputs.AnalyzerDependencies!.Count &&
      frozenGeneratorRequest.AnalyzerDependencies.Any(dependency => dependency.SandboxRelativePath.EndsWith(packageAnalyzerDependencyPath, StringComparison.Ordinal) &&
          dependency.Sha256 == Sha(packageDll)) &&
      frozenGeneratorRequest.AdditionalFiles.Single().VirtualPath == Path.GetFullPath(Path.Combine(
          packageAnalyzerCapture.Snapshot.SourceRoot, "rules.txt")) &&
      frozenGeneratorRequest.AnalyzerConfigs.Single().VirtualPath == Path.GetFullPath(Path.Combine(
          packageAnalyzerCapture.Snapshot.SourceRoot, ".editorconfig")) &&
      frozenGeneratorRequest.EmbeddedFiles.Single().VirtualPath == Path.GetFullPath(Path.Combine(
          packageAnalyzerCapture.Snapshot.SourceRoot, "embedded.xml")),
    "generator-request CLI must create an exact, canonical, configuration-bound frozen request without executing it");
string wrongGeneratorPinsPath = Path.Combine(projectRoot, "wrong-generator-host-pins.json");
await File.WriteAllBytesAsync(wrongGeneratorPinsPath,
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.SerializeHostPinsCanonical(generatorHostPins with
    {
        Roslyn = new("roslyn", Sha("different-roslyn"u8.ToArray()))
    }));
string refusedGeneratorRequestPath = Path.Combine(projectRoot, "refused-generator-request.json");
TextWriter generatorRequestErrorOriginal = Console.Error;
using var generatorRequestError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int refusedGeneratorRequestExit;
try
{
    Console.SetError(generatorRequestError);
    refusedGeneratorRequestExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "generator-request",
        "--capture", packageAnalyzerCapturePath, "--capture-sha256", Sha(packageAnalyzerCaptureBytes),
        "--pins", wrongGeneratorPinsPath, "--output", refusedGeneratorRequestPath]);
}
finally { Console.SetError(generatorRequestErrorOriginal); }
Check(refusedGeneratorRequestExit == 2 && !File.Exists(refusedGeneratorRequestPath) &&
      generatorRequestError.ToString().Contains("Roslyn pin", StringComparison.Ordinal),
    "generator-request CLI must refuse a host pin that does not match Core's loaded Roslyn image");
string duplicateCapturePath = Path.Combine(projectRoot, "duplicate-capture.json");
byte[] duplicateCaptureBytes = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(packageAnalyzerCaptureBytes)
    .Replace("{\"schemaVersion\":", "{\"schemaVersion\":\"duplicate\",\"schemaVersion\":", StringComparison.Ordinal));
await File.WriteAllBytesAsync(duplicateCapturePath, duplicateCaptureBytes);
string duplicateRequestPath = Path.Combine(projectRoot, "duplicate-generator-request.json");
TextWriter duplicateGeneratorErrorOriginal = Console.Error;
using StringWriter duplicateGeneratorError = new();
int duplicateGeneratorRequestExit;
try
{
    Console.SetError(duplicateGeneratorError);
    duplicateGeneratorRequestExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "generator-request",
        "--capture", duplicateCapturePath, "--capture-sha256", Sha(duplicateCaptureBytes),
        "--pins", generatorPinsPath, "--output", duplicateRequestPath]);
}
finally { Console.SetError(duplicateGeneratorErrorOriginal); }
Check(duplicateGeneratorRequestExit == 2 && !File.Exists(duplicateRequestPath) &&
      duplicateGeneratorError.ToString().Contains("duplicate JSON properties", StringComparison.Ordinal),
    "generator-request CLI must refuse duplicate capture properties before emitting a request");
packageAssetsWithAnalyzer["targets"]!["net11.0"]!["Example.Dependency/1.0.0"]!["analyzers"] = new JsonArray();
await File.WriteAllBytesAsync(assetsPath, JsonSerializer.SerializeToUtf8Bytes(packageAssetsWithAnalyzer));
string malformedPackageAssetsOutput = Path.Combine(projectRoot, "malformed-package-assets.json");
TextWriter originalMalformedAssetsError = Console.Error;
using StringWriter malformedAssetsError = new();
int malformedPackageAssetsExit;
try
{
    Console.SetError(malformedAssetsError);
    malformedPackageAssetsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", packageReferenceProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", malformedPackageAssetsOutput]);
}
finally { Console.SetError(originalMalformedAssetsError); }
Check(malformedPackageAssetsExit == 2 && !File.Exists(malformedPackageAssetsOutput) &&
      malformedAssetsError.ToString().Contains("malformed analyzers selection", StringComparison.Ordinal),
    "Malformed NuGet analyzer selection must fail closed instead of being treated as empty: " + malformedAssetsError);
string generatedTargetFrameworkProjectPath = Path.Combine(projectRoot, "GeneratedTargetFramework.csproj");
await File.WriteAllTextAsync(generatedTargetFrameworkProjectPath, (await File.ReadAllTextAsync(projectPath)).Replace(
    "<GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>",
    "<GenerateTargetFrameworkAttribute>true</GenerateTargetFrameworkAttribute>", StringComparison.Ordinal));
string generatedTargetFrameworkCapturePath = Path.Combine(projectRoot, "generated-target-framework-capture.json");
int generatedTargetFrameworkCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", generatedTargetFrameworkProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", generatedTargetFrameworkCapturePath]);
Check(generatedTargetFrameworkCaptureExit == 0 && File.Exists(generatedTargetFrameworkCapturePath),
    "SDK capture must include the exact TargetFrameworkAttribute source generated by the pinned SDK");
CSharpHlsProjectCaptureResultV1 generatedTargetFrameworkCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(generatedTargetFrameworkCapturePath), captureReadOptions)!;
Check(generatedTargetFrameworkCapture.Snapshot.Sources.Single(source => source.Path.StartsWith("sdk-generated/", StringComparison.Ordinal)) is
          { Sha256.Length: 64 } generatedTargetFrameworkSource &&
      Encoding.UTF8.GetString(Convert.FromBase64String(generatedTargetFrameworkSource.Base64))
          .Contains("TargetFrameworkAttribute", StringComparison.Ordinal),
    "generated target-framework source bytes and digest must be part of the frozen compiler snapshot");
string sdkDefaultProjectPath = Path.Combine(projectRoot, "SdkDefaults.csproj");
string sdkDefaultProject = (await File.ReadAllTextAsync(projectPath))
    .Replace("<EnableDefaultCompileItems>false</EnableDefaultCompileItems>",
        "<EnableDefaultCompileItems>true</EnableDefaultCompileItems>", StringComparison.Ordinal)
    .Replace("<Compile Include=\"logic.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"helper.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"other.cs\" />", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(sdkDefaultProjectPath, sdkDefaultProject);
string generatedSdkDefaultsProjectPath = Path.Combine(projectRoot, "GeneratedSdkDefaults.csproj");
string generatedSdkDefaultsProject = sdkDefaultProject
    .Replace("<GenerateAssemblyInfo>false</GenerateAssemblyInfo>", "", StringComparison.Ordinal)
    .Replace("<GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(generatedSdkDefaultsProjectPath, generatedSdkDefaultsProject);
string generatedSdkDefaultsCapturePath = Path.Combine(projectRoot, "generated-sdk-defaults-capture.json");
int generatedSdkDefaultsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", generatedSdkDefaultsProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", generatedSdkDefaultsCapturePath]);
Check(generatedSdkDefaultsExit == 0 && File.Exists(generatedSdkDefaultsCapturePath),
    "omitted SDK generated-source properties must capture default AssemblyInfo and target-framework inputs");
CSharpHlsProjectCaptureResultV1 generatedSdkDefaultsCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(generatedSdkDefaultsCapturePath), captureReadOptions)!;
Check(generatedSdkDefaultsCapture.Snapshot.Sources.Count(source => source.Path.StartsWith("sdk-generated/", StringComparison.Ordinal)) == 2,
    "pinned SDK AssemblyInfo and target-framework generated Compile inputs must both enter the snapshot");
string sdkDefaultCapturePath = Path.Combine(projectRoot, "sdk-default-capture.json");
int sdkDefaultCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkDefaultProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", sdkDefaultCapturePath]);
Check(sdkDefaultCaptureExit == 0 && File.Exists(sdkDefaultCapturePath),
    "pinned SDK default Compile items must capture without explicit Include rows");
CSharpHlsProjectCaptureResultV1 sdkDefaultCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(sdkDefaultCapturePath), captureReadOptions)!;
Check(sdkDefaultCapture.Coverage == "ProjectEvaluated" &&
      sdkDefaultCapture.Snapshot.Coverage == "ProjectEvaluated" && sdkDefaultCapture.Snapshot.CompileItemMode == "SdkDefaults" &&
      sdkDefaultCapture.Snapshot.Sources.Select(s => s.Path).Order(StringComparer.Ordinal)
          .SequenceEqual(new[] { "helper.cs", "logic.cs", "other.cs" }, StringComparer.Ordinal),
    "SDK-default compile capture must snapshot the exact evaluated source set with distinct coverage");
string implicitSdkDefaultsProjectPath = Path.Combine(projectRoot, "ImplicitSdkDefaults.csproj");
string implicitSdkDefaultsProject = sdkDefaultProject.Replace(
    "<EnableDefaultCompileItems>true</EnableDefaultCompileItems>", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(implicitSdkDefaultsProjectPath, implicitSdkDefaultsProject);
string implicitSdkDefaultsCapturePath = Path.Combine(projectRoot, "implicit-sdk-defaults-capture.json");
int implicitSdkDefaultsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", implicitSdkDefaultsProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", implicitSdkDefaultsCapturePath]);
Check(implicitSdkDefaultsExit == 0 && File.Exists(implicitSdkDefaultsCapturePath),
    "omitted EnableDefaultCompileItems must use the pinned SDK default and capture its evaluated source set");
string implicitScalarDefaultsProjectPath = Path.Combine(projectRoot, "ImplicitScalarDefaults.csproj");
string implicitScalarDefaultsProject = implicitSdkDefaultsProject
    .Replace("<ImplicitUsings>disable</ImplicitUsings>", "", StringComparison.Ordinal)
    .Replace("<Nullable>disable</Nullable>", "", StringComparison.Ordinal)
    .Replace("<OutputType>Library</OutputType>", "", StringComparison.Ordinal)
    .Replace("<AllowUnsafeBlocks>false</AllowUnsafeBlocks>", "", StringComparison.Ordinal)
    .Replace("<AssemblyName>HlsSmoke</AssemblyName>", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(implicitScalarDefaultsProjectPath, implicitScalarDefaultsProject);
string implicitScalarDefaultsCapturePath = Path.Combine(projectRoot, "implicit-scalar-defaults-capture.json");
int implicitScalarDefaultsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", implicitScalarDefaultsProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", implicitScalarDefaultsCapturePath]);
Check(implicitScalarDefaultsExit == 0 && File.Exists(implicitScalarDefaultsCapturePath),
    "safe omitted scalar project properties must be captured only at their pinned SDK values");
string sdkDefaultLanguageProjectPath = Path.Combine(projectRoot, "SdkDefaultLanguage.csproj");
string sdkDefaultLanguageProject = sdkDefaultProject.Replace("<LangVersion>15.0</LangVersion>", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(sdkDefaultLanguageProjectPath, sdkDefaultLanguageProject);
string sdkDefaultLanguageCapturePath = Path.Combine(projectRoot, "sdk-default-language-capture.json");
int sdkDefaultLanguageExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkDefaultLanguageProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", sdkDefaultLanguageCapturePath]);
Check(sdkDefaultLanguageExit == 0 && File.Exists(sdkDefaultLanguageCapturePath),
    "pinned SDK default LangVersion must be accepted when evaluation resolves it to 15.0");
string unsupportedLanguageProjectPath = Path.Combine(projectRoot, "UnsupportedLanguage.csproj");
await File.WriteAllTextAsync(unsupportedLanguageProjectPath,
    sdkDefaultProject.Replace("<LangVersion>15.0</LangVersion>", "<LangVersion>14.0</LangVersion>", StringComparison.Ordinal));
string unsupportedLanguageCapturePath = Path.Combine(projectRoot, "unsupported-language-capture.json");
int unsupportedLanguageExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", unsupportedLanguageProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", unsupportedLanguageCapturePath]);
Check(unsupportedLanguageExit == 2 && !File.Exists(unsupportedLanguageCapturePath),
    "unsupported explicit LangVersion must fail closed");
string sdkRoslynReference = Path.Combine(dotnetRoot, "sdk", CSharpHlsRequestReaderV2.BuildSdkVersion,
    "Roslyn", "bincore", "Microsoft.CodeAnalysis.dll");
Directory.CreateDirectory(Path.Combine(projectRoot, "lib"));
string projectReferenceCopy = Path.Combine(projectRoot, "lib", "Microsoft.CodeAnalysis.dll");
File.Copy(sdkRoslynReference, projectReferenceCopy);
string projectReferenceProjectPath = Path.Combine(projectRoot, "ProjectReference.csproj");
await File.WriteAllTextAsync(projectReferenceProjectPath, sdkDefaultProject.Replace("</Project>",
    "  <ItemGroup><Reference Include=\"Microsoft.CodeAnalysis\"><HintPath>lib/Microsoft.CodeAnalysis.dll</HintPath></Reference></ItemGroup>\n</Project>",
    StringComparison.Ordinal));
string projectReferenceCapturePath = Path.Combine(projectRoot, "project-reference-capture.json");
int projectReferenceCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", projectReferenceProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", projectReferenceCapturePath]);
Check(projectReferenceCaptureExit == 0 && File.Exists(projectReferenceCapturePath),
    "bounded file-backed project references must be captured as pinned metadata images");
CSharpHlsProjectCaptureResultV1 projectReferenceCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(projectReferenceCapturePath), captureReadOptions)!;
string projectReferenceSha = Sha(await File.ReadAllBytesAsync(projectReferenceCopy));
Check(projectReferenceCapture.Snapshot.MetadataReferences.Any(r => r.Path == "refs/project/lib/Microsoft.CodeAnalysis.dll" &&
      r.Sha256 == projectReferenceSha),
    "project metadata reference capture must bind the relative path and exact DLL bytes");
string projectGraphProjectPath = Path.Combine(projectRoot, "ProjectGraph.csproj");
string childProjectDirectory = Path.Combine(projectRoot, "child");
Directory.CreateDirectory(childProjectDirectory);
Directory.CreateDirectory(Path.Combine(childProjectDirectory, "lib"));
File.Copy(Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"),
    Path.Combine(childProjectDirectory, "lib", "CircuitWeave.Contracts.dll"));
await File.WriteAllTextAsync(Path.Combine(childProjectDirectory, "Helper.cs"),
    "using CircuitWeave.Contracts; namespace HlsChild { public static class Helper { public static uint Add(uint a, uint b) => unchecked(a + b); [HwCombinational] public static uint Triple(uint value) => unchecked(value + value + value); } }");
string graphRootSourcePath = Path.Combine(projectRoot, "GraphRoot.cs");
string graphRootSourceText = "namespace GraphRoot { public static class Logic { public static uint Add(uint a, uint b) => HlsChild.Helper.Add(a, b); } }";
await File.WriteAllTextAsync(graphRootSourcePath, graphRootSourceText);
await File.WriteAllTextAsync(Path.Combine(childProjectDirectory, "Child.csproj"), """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net11.0</TargetFramework><LangVersion>15.0</LangVersion>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems><ImplicitUsings>disable</ImplicitUsings>
        <Nullable>disable</Nullable><OutputType>Library</OutputType><GenerateAssemblyInfo>false</GenerateAssemblyInfo>
        <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute><AllowUnsafeBlocks>false</AllowUnsafeBlocks>
        <AssemblyName>HlsChild</AssemblyName><DefineConstants>HLS_CHILD</DefineConstants>
      </PropertyGroup>
      <ItemGroup><Compile Include="Helper.cs" /><Reference Include="CircuitWeave.Contracts"><HintPath>lib/CircuitWeave.Contracts.dll</HintPath></Reference></ItemGroup>
    </Project>
    """);
string graphRootProjectText = (await File.ReadAllTextAsync(projectPath))
    .Replace("<AssemblyName>HlsSmoke</AssemblyName>", "<AssemblyName>GraphRoot</AssemblyName>", StringComparison.Ordinal)
    .Replace("<Compile Include=\"logic.cs\" />", "<Compile Include=\"GraphRoot.cs\" />", StringComparison.Ordinal)
    .Replace("        <Compile Include=\"helper.cs\" />\n", "", StringComparison.Ordinal)
    .Replace("        <Compile Include=\"other.cs\" />\n", "", StringComparison.Ordinal)
    .Replace("</Project>", "  <ItemGroup><ProjectReference Include=\"child/Child.csproj\" /></ItemGroup>\n</Project>", StringComparison.Ordinal);
File.Delete(Path.Combine(projectRoot, ".editorconfig"));
await File.WriteAllTextAsync(projectGraphProjectPath, graphRootProjectText);
string projectGraphCapturePath = Path.Combine(projectRoot, "project-graph-capture.json");
TextWriter projectGraphErrorOriginal = Console.Error;
using var projectGraphError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int projectGraphExit;
try
{
    Console.SetError(projectGraphError);
    projectGraphExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", projectGraphProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", projectGraphCapturePath]);
}
finally { Console.SetError(projectGraphErrorOriginal); }
Check(projectGraphExit == 0 && File.Exists(projectGraphCapturePath) &&
      projectGraphError.ToString().Length == 0,
    "bounded SDK capture must recursively capture same-TFM ProjectReference compilation nodes: " + projectGraphError);
CSharpHlsProjectCaptureResultV1 projectGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(projectGraphCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 childGraphNode = projectGraphCapture.Snapshot.ProjectReferences!.Single();
Check(childGraphNode.AssemblyName == "HlsChild" && childGraphNode.TargetFramework == "net11.0" &&
      childGraphNode.Configuration == "Debug" && childGraphNode.Sources.Single().Path == "Helper.cs" &&
      childGraphNode.Sources.Single().Sha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Helper.cs"))) &&
      childGraphNode.ProjectSha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Child.csproj"))),
    "ProjectReference node must bind child project, TFM/configuration and exact source bytes");
await File.WriteAllTextAsync(Path.Combine(childProjectDirectory, "analyzer-data.txt"), "child analyzer data");
string childWithInputsProjectPath = Path.Combine(childProjectDirectory, "ChildWithInputs.csproj");
await File.WriteAllTextAsync(childWithInputsProjectPath, (await File.ReadAllTextAsync(Path.Combine(childProjectDirectory, "Child.csproj")))
    .Replace("</Project>", "  <ItemGroup><AdditionalFiles Include=\"analyzer-data.txt\" /></ItemGroup>\n</Project>", StringComparison.Ordinal));
string graphWithInputsPath = Path.Combine(projectRoot, "ProjectGraphWithInputs.csproj");
await File.WriteAllTextAsync(graphWithInputsPath, graphRootProjectText.Replace("child/Child.csproj",
    "child/ChildWithInputs.csproj", StringComparison.Ordinal));
string graphWithInputsCapturePath = Path.Combine(projectRoot, "project-graph-with-inputs.json");
int graphWithInputsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", graphWithInputsPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", graphWithInputsCapturePath]);
Check(graphWithInputsExit == 0 && File.Exists(graphWithInputsCapturePath),
    "project graph capture must retain per-node analyzer inputs instead of dropping them");
CSharpHlsProjectCaptureResultV1 graphWithInputsCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(graphWithInputsCapturePath), captureReadOptions)!;
Check(graphWithInputsCapture.Snapshot.ProjectReferences!.Single().GeneratorInputs?.AdditionalFiles.Single() is
          { Path: "additional/analyzer-data.txt", Sha256: var childAdditionalSha } &&
      childAdditionalSha == Sha("child analyzer data"u8.ToArray()),
    "ProjectReference AdditionalFiles must be captured on their owning compilation node");
string outsideReferencePath = Path.Combine(Path.GetDirectoryName(projectRoot)!, Path.GetFileName(projectRoot) + "-outside.dll");
File.Copy(projectReferenceCopy, outsideReferencePath);
string escapingReferenceProject = Path.Combine(projectRoot, "EscapingReference.csproj");
await File.WriteAllTextAsync(escapingReferenceProject, sdkDefaultProject.Replace("</Project>",
    "  <ItemGroup><Reference Include=\"Outside\"><HintPath>../" + Path.GetFileName(outsideReferencePath) +
    "</HintPath></Reference></ItemGroup>\n</Project>", StringComparison.Ordinal));
string escapingReferenceCapturePath = Path.Combine(projectRoot, "escaping-reference-capture.json");
int escapingReferenceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", escapingReferenceProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", escapingReferenceCapturePath]);
File.Delete(outsideReferencePath);
Check(escapingReferenceExit == 2 && !File.Exists(escapingReferenceCapturePath),
    "project reference paths escaping the captured project root must fail closed");
string mismatchedPackCapturePath = Path.Combine(projectRoot, "mismatched-pack-capture.json");
TextWriter mismatchErrorOriginal = Console.Error;
using var mismatchCaptureError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int mismatchedPackCaptureExit;
try
{
    Console.SetError(mismatchCaptureError);
    mismatchedPackCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", projectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack10,
        "--output", mismatchedPackCapturePath]);
}
finally { Console.SetError(mismatchErrorOriginal); }
Check(mismatchedPackCaptureExit == 2 && !File.Exists(mismatchedPackCapturePath),
    "SDK project capture must refuse a reference pack whose TFM/version differs from the project");
var sourceRows = projectCapture.Snapshot.Sources.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray();
var metadataRows = projectCapture.Snapshot.MetadataReferences.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray();
var pinnedHlsInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
var hlsToolchain = new HwToolchainIdentity(CSharpHlsRequestReaderV2.BuildSdkVersion, "15.0", "hwp-scalar-v1", "circt",
    typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
string hlsSnapshotDigest = pinnedHlsInputs.ComputeInputsDigest(hlsToolchain);
byte[] sandboxAnalyzerBytes = "generator-image"u8.ToArray();
RoslynSandboxBlob sandboxAnalyzer = new("analyzers/Fixture.Generator.dll", sandboxAnalyzerBytes, Sha(sandboxAnalyzerBytes));
var capturedGeneratorInputs = projectCapture.Snapshot.GeneratorInputs! with
{
    Analyzers = [new CSharpHlsSnapshotFileV1(sandboxAnalyzer.SandboxRelativePath, sandboxAnalyzer.Sha256,
        Convert.ToBase64String(sandboxAnalyzerBytes))]
};
var generatorSnapshot = projectCapture.Snapshot with { GeneratorInputs = capturedGeneratorInputs };
string generatorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(capturedGeneratorInputs);
var pinnedGeneratorInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode,
    generatorInputsDigest: generatorInputsDigest);
string observerInputSnapshotDigest = pinnedGeneratorInputs.ComputeInputsDigest(hlsToolchain);
byte[] sandboxProfile = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.roslyn-generator-profile/v3",
    assemblyName = projectCapture.Snapshot.AssemblyName,
    outputKind = "dll", optimizationLevel = projectCapture.Configuration.ToLowerInvariant(), deterministic = true, allowUnsafe = false,
    languageVersion = "15.0", documentationMode = "parse", sourceKind = "regular", sourceEncoding = "utf-8",
    nullableMode = "disable", checkOverflow = false, defines = projectCapture.Snapshot.Defines, features = Array.Empty<string>()
});
var sandboxRequest = new RoslynGeneratorSandboxRequest(
    new RoslynSandboxBlob("profile/csc.json", sandboxProfile, Sha(sandboxProfile)),
    projectCapture.Snapshot.Sources.Select(source =>
    {
        byte[] bytes = Convert.FromBase64String(source.Base64);
        return new RoslynSandboxBlob("sources/" + source.Path, bytes, source.Sha256, source.Path);
    }),
    projectCapture.Snapshot.MetadataReferences.Select(reference =>
    {
        byte[] bytes = Convert.FromBase64String(reference.Base64);
        return new RoslynSandboxBlob("references/" + reference.Path, bytes, reference.Sha256, reference.Path);
    }),
    [sandboxAnalyzer],
    capturedGeneratorInputs.AdditionalFiles.Select(file => new RoslynSandboxBlob(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256,
        Path.GetFullPath(Path.Combine(projectCapture.Snapshot.SourceRoot, file.Path["additional/".Length..])))),
    new("roslyn", Sha("roslyn"u8.ToArray())), new("runtime", Sha("runtime"u8.ToArray())),
    new("driver", Sha("driver"u8.ToArray())), new(1_000, 1_000, 16 * 1024 * 1024, 1, 1_000, 8, 2 * 1024 * 1024, 1 * 1024 * 1024),
    capturedGeneratorInputs.AnalyzerConfigs.Select(file => new RoslynSandboxBlob(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256,
        Path.GetFullPath(Path.Combine(projectCapture.Snapshot.SourceRoot, file.Path["analyzer-configs/".Length..])))),
    capturedGeneratorInputs.EmbeddedFiles.Select(file => new RoslynSandboxBlob(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256,
        Path.GetFullPath(Path.Combine(projectCapture.Snapshot.SourceRoot, file.Path["embedded/".Length..])))),
    capturedGeneratorInputs.AnalyzerDependencies!.Select(file => new RoslynSandboxBlob(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)));
byte[] generatedBySandbox = "namespace GeneratedFixture;"u8.ToArray();
var sandboxOutput = new RoslynGeneratedSource("Fixture.g.cs", generatedBySandbox, Sha(generatedBySandbox),
    "Fixture.Generator.Image::Fixture.Generator", sandboxAnalyzer.SandboxRelativePath, sandboxAnalyzer.Sha256);
byte[] sandboxRequestDocument = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(sandboxRequest);
var sandboxResult = new RoslynGeneratorSandboxResult(sandboxRequest.RequestDigest, 0, false, false,
    Sha("fixture-worker-stdout"u8.ToArray()), Sha("fixture-worker-stderr"u8.ToArray()),
    [sandboxOutput], SandboxReceipt(sandboxRequest));
CSharpHlsGeneratedSourceManifestV1 generatedManifest = await CSharpHlsGeneratedSourceManifestV1.ObserveAsync(
    new FixtureRoslynGeneratorSandboxHost(sandboxResult), sandboxRequestDocument, Sha(sandboxRequestDocument), observerInputSnapshotDigest);
byte[] generatedManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(generatedManifest);
CSharpHlsGeneratedSourceManifestV1 parsedGeneratedManifest = CSharpHlsGeneratedSourceManifestV1.Read(
    generatedManifestBytes, Sha(generatedManifestBytes), observerInputSnapshotDigest, sandboxRequest);
using (ECDsa attestationKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    byte[] publicKey = Encoding.UTF8.GetBytes(attestationKey.ExportSubjectPublicKeyInfoPem());
    RoslynGeneratorExecutionAttestationV1 attestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        "fixture-root-issuer-v1", attestationKey.ExportPkcs8PrivateKeyPem(),
        Sha(sandboxRequestDocument), observerInputSnapshotDigest, generatedManifestBytes,
        generatedManifest.Sources.Count, sandboxRequest, sandboxResult.Receipt, DateTimeOffset.UtcNow);
    byte[] signedBytes = RoslynGeneratorExecutionAttestationV1Codec.SerializeCanonical(attestation);
    RoslynGeneratorExecutionAttestationV1 decoded = RoslynGeneratorExecutionAttestationV1Codec.Read(signedBytes);
    bool verified = RoslynGeneratorExecutionAttestationV1Codec.Verify(decoded, "fixture-root-issuer-v1",
        publicKey, Sha(publicKey), Sha(sandboxRequestDocument), observerInputSnapshotDigest,
        generatedManifestBytes, generatedManifest.Sources.Count, sandboxRequest, DateTimeOffset.UtcNow);
    byte[] changedManifest = generatedManifestBytes.Concat(new byte[] { (byte)' ' }).ToArray();
    bool rejectedChangedManifest = !RoslynGeneratorExecutionAttestationV1Codec.Verify(decoded,
        "fixture-root-issuer-v1", publicKey, Sha(publicKey), Sha(sandboxRequestDocument),
        observerInputSnapshotDigest, changedManifest, generatedManifest.Sources.Count, sandboxRequest, DateTimeOffset.UtcNow);
    bool rejectedWrongKey = !RoslynGeneratorExecutionAttestationV1Codec.Verify(decoded,
        "different-key", publicKey, Sha(publicKey), Sha(sandboxRequestDocument),
        observerInputSnapshotDigest, generatedManifestBytes, generatedManifest.Sources.Count, sandboxRequest, DateTimeOffset.UtcNow);
    Check(verified && rejectedChangedManifest && rejectedWrongKey,
        "signed generator attestation must bind the exact manifest and an externally pinned issuer key");
}
Check(parsedGeneratedManifest.Sources.Single().Path.StartsWith("generated/", StringComparison.Ordinal) &&
      parsedGeneratedManifest.Sources.Single().GeneratorTypeIdentity == sandboxOutput.GeneratorTypeIdentity &&
      parsedGeneratedManifest.Evidence == "StructuralOnly" && parsedGeneratedManifest.Execution == "NotEstablished",
    "versioned generated-source manifest must bind output bytes, analyzer and generator to the exact snapshot without upgrading trust");
byte[] releaseProfileBytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sandboxRequest.Profile.Bytes)
    .Replace("\"optimizationLevel\":\"debug\"", "\"optimizationLevel\":\"release\"", StringComparison.Ordinal));
var releaseProfileRequest = new RoslynGeneratorSandboxRequest(
    new RoslynSandboxBlob("profile/csc.json", releaseProfileBytes, Sha(releaseProfileBytes)),
    sandboxRequest.Sources, sandboxRequest.References, sandboxRequest.Analyzers,
    sandboxRequest.AdditionalFiles, sandboxRequest.Roslyn, sandboxRequest.Runtime,
    sandboxRequest.Driver, sandboxRequest.Limits, sandboxRequest.AnalyzerConfigs, sandboxRequest.EmbeddedFiles);
CSharpHlsGeneratedSourceManifestV1 releaseProfileManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    observerInputSnapshotDigest, releaseProfileRequest, [sandboxOutput]);
bool rejectedConfigurationMismatch = false;
try
{
    _ = releaseProfileManifest.AttachToSnapshot(generatorSnapshot, projectCapture.Configuration,
        hlsToolchain, releaseProfileRequest);
}
catch (InvalidDataException) { rejectedConfigurationMismatch = true; }
Check(rejectedConfigurationMismatch,
    "generated-source observer must refuse a Release compiler profile for a captured Debug project");
bool rejectedWrongGeneratedAnalyzer = false;
try
{
    _ = CSharpHlsGeneratedSourceManifestV1.Create(observerInputSnapshotDigest, sandboxRequest,
        [new RoslynGeneratedSource("Fixture.g.cs", generatedBySandbox, Sha(generatedBySandbox),
            "Fixture.Other::Fixture.Generator", sandboxAnalyzer.SandboxRelativePath, Sha("different analyzer"u8.ToArray()))]);
}
catch (InvalidDataException) { rejectedWrongGeneratedAnalyzer = true; }
Check(rejectedWrongGeneratedAnalyzer, "generated-source manifest must refuse an analyzer SHA absent from the frozen sandbox request");
var alternateConfigurationInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    "Release", projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
Check(alternateConfigurationInputs.ComputeInputsDigest(hlsToolchain) != hlsSnapshotDigest,
    "snapshot digest must bind TFM/configuration/project SHA as compiler inputs");
var alternateTfmInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, "net10.0", projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
var alternateProjectInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, projectCapture.TargetFramework, new string('b', 64),
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
Check(alternateTfmInputs.ComputeInputsDigest(hlsToolchain) != hlsSnapshotDigest &&
      alternateProjectInputs.ComputeInputsDigest(hlsToolchain) != hlsSnapshotDigest,
    "snapshot digest must change when the target framework or captured project identity changes");
string positiveSourceText = Encoding.UTF8.GetString(positiveSource);
int tickDeclarationStart = positiveSourceText.IndexOf("[HwClocked", StringComparison.Ordinal);
int tickAttributeStart = positiveSourceText.IndexOf("HwClocked", StringComparison.Ordinal);
int tickAttributeLength = positiveSourceText.IndexOf(']', tickAttributeStart) - tickAttributeStart;
int tickDeclarationLength = positiveSourceText.IndexOf(';', tickDeclarationStart) - tickDeclarationStart + 1;
int futureIntentStart = positiveSourceText.IndexOf("[HwCombinational", StringComparison.Ordinal);
int futureIntentLength = positiveSourceText.IndexOf(';', futureIntentStart) - futureIntentStart + 1;
int futureTypeIntentStart = positiveSourceText.IndexOf("[HwCombinational] public static uint Run", StringComparison.Ordinal);
int futureTypeIntentLength = positiveSourceText.IndexOf(";", futureTypeIntentStart, StringComparison.Ordinal) - futureTypeIntentStart + 1;
int stateIntentStart = positiveSourceText.IndexOf("[HwRegister", StringComparison.Ordinal);
int stateIntentLength = positiveSourceText.IndexOf(';', stateIntentStart) - stateIntentStart + 1;
int rootDeclarationStart = positiveSourceText.IndexOf("public static uint Add", StringComparison.Ordinal);
int rootDeclarationLength = positiveSourceText.IndexOf(';', rootDeclarationStart) - rootDeclarationStart + 1;
var companionSet = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, hlsSnapshotDigest,
    [new("hls-smoke-add", "HlsSmoke", "logic.cs", Sha(positiveSource), rootDeclarationStart, rootDeclarationLength,
        "HlsSmoke.Logic", "Add", "method", 0,
        ["System.UInt32", "System.UInt32"], "System.UInt32", "hls_add", "hls-smoke-add", 32, "unsigned", "wrap", 0, 1)]);
var sdkDefaultInputs = new PinnedRoslynCandidateInputs(sdkDefaultCapture.Snapshot.PrimarySourcePath,
    sdkDefaultCapture.Snapshot.AssemblyName,
    sdkDefaultCapture.Snapshot.Sources.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray(),
    sdkDefaultCapture.Snapshot.MetadataReferences.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray(),
    sdkDefaultCapture.Snapshot.Defines, sdkDefaultCapture.Configuration, sdkDefaultCapture.TargetFramework,
    sdkDefaultCapture.ProjectSha256, sdkDefaultCapture.Snapshot.Coverage,
    sdkDefaultCapture.Snapshot.CompileItemMode);
string sdkDefaultDigest = sdkDefaultInputs.ComputeInputsDigest(hlsToolchain);
var sdkDefaultCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet with { SnapshotSha256 = sdkDefaultDigest });
var sdkDefaultResolution = CSharpHlsCompanionResolverV1.Resolve(sdkDefaultCompanion, sdkDefaultDigest,
    "https://example.invalid/cw-hls-smoke", "0123456789abcdef0123456789abcdef01234567", sdkDefaultInputs, hlsToolchain);
Check(sdkDefaultResolution.Status == "Resolved" && sdkDefaultResolution.Bindings.Single().Source.Path == "logic.cs",
    "SDK-default multi-file capture must resolve a hardware root outside the snapshot's primary source file");
byte[] companionJson = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet);
Check(CSharpHlsCompanionSchemas.Parse(companionJson).Roots.Single().RootId == "hls-smoke-add",
    "canonical companion round-trip must preserve root identity");
byte[] generatedCompanionSource = CSharpHlsCompanionCSharpSourceV1.Generate(companionSet);
Check(generatedCompanionSource.SequenceEqual(CSharpHlsCompanionCSharpSourceV1.Generate(companionSet)),
    "sealed attributed companion source must be deterministic");
Check(!Encoding.UTF8.GetString(generatedCompanionSource).Contains('\r') && generatedCompanionSource[^1] == (byte)'\n',
    "canonical attributed companion source must use platform-independent LF line endings");
var generatedCompanionTree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
    Encoding.UTF8.GetString(generatedCompanionSource), new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest), "HardwareCompanions.g.cs");
var generatedCompanionCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("GeneratedCompanionSmoke",
    [generatedCompanionTree],
    [Microsoft.CodeAnalysis.MetadataReference.CreateFromImage(runtimeCorelib),
     Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll")),
     Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(CSharpHlsCompanionSetAttribute).Assembly.Location)],
    new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
Check(!generatedCompanionCompilation.GetDiagnostics().Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error),
    "generated separate sealed companion classes and hardware-intent attributes must compile: " +
    string.Join(" | ", generatedCompanionCompilation.GetDiagnostics().Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
var generatedSetSymbol = generatedCompanionCompilation.Assembly.GetTypeByMetadataName("CircuitWeave.GeneratedCompanions.HardwareCompanions");
var generatedRootSymbol = generatedSetSymbol?.GetTypeMembers().SingleOrDefault();
Check(generatedSetSymbol?.IsSealed == true && generatedRootSymbol?.IsSealed == true &&
      generatedSetSymbol.GetAttributes().Any(a => a.AttributeClass?.Name == nameof(CSharpHlsCompanionSetAttribute)) &&
      generatedRootSymbol.GetAttributes().Any(a => a.AttributeClass?.Name == nameof(CSharpHlsCompanionRootAttribute)) &&
      generatedRootSymbol.GetAttributes().Any(a => a.AttributeClass?.Name == nameof(HwCombinationalAttribute)),
    "generated sealed companion declarations must carry schema, exact-root and existing hardware-intent attributes");
Check(CSharpHlsCompanionResolverV1.Parse(generatedCompanionSource).Roots.Single().RootId == "hls-smoke-add",
    "producer companion parser must consume canonical attributed C# companion source");
byte[] tamperedCompanionSource = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(generatedCompanionSource)
    .Replace("HwCombinational", "HwClocked", StringComparison.Ordinal));
bool rejectedTamperedCompanionSource = false;
try { _ = CSharpHlsCompanionResolverV1.Parse(tamperedCompanionSource); }
catch (InvalidDataException) { rejectedTamperedCompanionSource = true; }
Check(rejectedTamperedCompanionSource, "C# companion attributes must match the embedded canonical model byte-for-byte");
int subtractStart = positiveSourceText.IndexOf("public static uint Subtract", StringComparison.Ordinal);
int subtractLength = positiveSourceText.IndexOf(';', subtractStart) - subtractStart + 1;
int divideStart = positiveSourceText.IndexOf("public static uint Divide", StringComparison.Ordinal);
int divideLength = positiveSourceText.IndexOf(';', divideStart) - divideStart + 1;
int divideOperationStart = positiveSourceText.IndexOf("a / b", divideStart, StringComparison.Ordinal);
int notEqualStart = positiveSourceText.IndexOf("public static uint NotEqual", StringComparison.Ordinal);
int notEqualLength = positiveSourceText.IndexOf(';', notEqualStart) - notEqualStart + 1;
int notEqualOperationStart = positiveSourceText.IndexOf("a != b", notEqualStart, StringComparison.Ordinal);
var multiRootCompanionSet = companionSet with
{
    Roots = [companionSet.Roots.Single(),
        companionSet.Roots.Single() with
        {
            RootId = "hls-smoke-tick", DeclarationStart = tickDeclarationStart, DeclarationLength = tickDeclarationLength,
            Member = "Tick", ParameterTypes = ["System.UInt32"], ModuleName = "hls_tick", SemanticId = "hls-smoke-tick"
        },
        companionSet.Roots.Single() with
        {
            RootId = "hls-smoke-future", DeclarationStart = futureIntentStart, DeclarationLength = futureIntentLength,
            Member = "Future", ParameterTypes = ["System.UInt32"], ModuleName = "hls_future", SemanticId = "hls-smoke-future"
        },
        companionSet.Roots.Single() with
        {
            RootId = "hls-smoke-subtract", DeclarationStart = subtractStart, DeclarationLength = subtractLength,
            Member = "Subtract", ModuleName = "hls_subtract", SemanticId = "hls-smoke-subtract"
        },
        companionSet.Roots.Single() with
        {
            RootId = "hls-smoke-divide", DeclarationStart = divideStart, DeclarationLength = divideLength,
            Member = "Divide", ModuleName = "hls_divide", SemanticId = "hls-smoke-divide"
        },
        companionSet.Roots.Single() with
        {
            RootId = "hls-smoke-not-equal", DeclarationStart = notEqualStart, DeclarationLength = notEqualLength,
            Member = "NotEqual", ModuleName = "hls_not_equal", SemanticId = "hls-smoke-not-equal"
        },
        companionSet.Roots.Single() with
        {
            RootId = "hls-unmatched-root", SourceSha256 = new string('a', 64),
            ModuleName = "hls_unmatched", SemanticId = "hls-unmatched"
        }]
};
byte[] multiRootCompanionSource = CSharpHlsCompanionCSharpSourceV1.Generate(multiRootCompanionSet);
byte[] unknownCompanionField = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(companionJson).TrimEnd('}') + ",\"unknown\":true}");
bool rejectedUnknownCompanionField = false;
try { _ = CSharpHlsCompanionSchemas.Parse(unknownCompanionField); }
catch (Exception ex) when (ex is InvalidDataException or JsonException) { rejectedUnknownCompanionField = true; }
Check(rejectedUnknownCompanionField, "strict companion JSON must reject unknown fields");
byte[] staleSpanCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet with
{
    Roots = [companionSet.Roots.Single() with { DeclarationStart = rootDeclarationStart + 1 }]
});
var staleSpanResolution = CSharpHlsCompanionResolverV1.Resolve(staleSpanCompanion, hlsSnapshotDigest,
    "https://example.invalid/cw-hls-smoke", "0123456789abcdef0123456789abcdef01234567", pinnedHlsInputs, hlsToolchain);
Check(staleSpanResolution.Status == "Refused" && staleSpanResolution.Code == "CWHLS1106",
    "companion resolver must refuse a declaration span that differs from the exact Roslyn overload");
string? firtoolPath = Environment.GetEnvironmentVariable("CWINT05_FIRTOOL");
var hlsProducerToolchain = new CSharpHlsToolchainV1(CSharpHlsRequestReaderV2.BuildSdkVersion,
    "15.0", typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString(),
    CirctExecutablePath: string.IsNullOrWhiteSpace(firtoolPath) ? null : firtoolPath,
    CirctExecutableSha256: string.IsNullOrWhiteSpace(firtoolPath)
        ? null : CirctScalarCandidateEmitter.QualifiedExecutableSha256);
var positiveRequest = new CSharpHlsRequestV2(CSharpHlsRequestReaderV2.Schema, CSharpHlsRequestReaderV2.Profile,
    projectCapture.Configuration,
    projectCapture.Snapshot with { SourceRoot = @"C:\cw-hls\fixture", GeneratorInputs = null },
    new CSharpHlsRootSelectorV1("HlsSmoke.Logic", "Add", ["System.UInt32", "System.UInt32"], "System.UInt32"),
    new CSharpHlsIntentV1("hls_add", "hls-smoke-add", 32, "unsigned"),
    new CSharpHlsTargetV1("generic", "portable"),
    hlsProducerToolchain,
    new CSharpHlsSourceIdentityV1("https://example.invalid/cw-hls-smoke", "0123456789abcdef0123456789abcdef01234567"),
    new CSharpHlsCompanionPayloadV1(Sha(multiRootCompanionSource), Convert.ToBase64String(multiRootCompanionSource)));
var generatedSourceEntries = generatedManifest.ToSnapshotEntries();
var generatedSnapshot = generatedManifest.AttachToSnapshot(generatorSnapshot,
    positiveRequest.Configuration, hlsToolchain, sandboxRequest);
var attachCapture = projectCapture with { Snapshot = generatorSnapshot };
byte[] attachCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(attachCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
byte[] attachRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(sandboxRequest);
byte[] attachManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(generatedManifest);
string attachCapturePath = Path.Combine(projectRoot, "attach-generated-input.json");
string attachRequestPath = Path.Combine(projectRoot, "attach-generated-request.json");
string attachManifestPath = Path.Combine(projectRoot, "attach-generated-manifest.json");
string attachOutputPath = Path.Combine(projectRoot, "attach-generated-output.json");
await File.WriteAllBytesAsync(attachCapturePath, attachCaptureBytes);
await File.WriteAllBytesAsync(attachRequestPath, attachRequestBytes);
await File.WriteAllBytesAsync(attachManifestPath, attachManifestBytes);
int attachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
    "--capture", attachCapturePath, "--capture-sha256", Sha(attachCaptureBytes),
    "--request", attachRequestPath, "--request-sha256", Sha(attachRequestBytes),
    "--manifest", attachManifestPath, "--manifest-sha256", Sha(attachManifestBytes),
    "--output", attachOutputPath]);
Check(attachExit == 0 && File.Exists(attachOutputPath),
    "attach-generated CLI must produce one capture with snapshot-bound generated inputs");
using (JsonDocument attachedCaptureDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(attachOutputPath)))
    Check(attachedCaptureDocument.RootElement.GetProperty("snapshot").GetProperty("generatedSources").GetArrayLength() == 1,
        "attach-generated CLI must preserve exact generated source rows in the captured snapshot");
CSharpHlsGeneratedSourceManifestV1 zeroOutputManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    generatedManifest.InputSnapshotSha256, sandboxRequest, []);
CSharpHlsSnapshotV1 zeroOutputSnapshot = zeroOutputManifest.AttachToSnapshot(generatorSnapshot,
    positiveRequest.Configuration, hlsToolchain, sandboxRequest);
Check(zeroOutputSnapshot.GeneratedSources?.Count == 0 &&
      zeroOutputSnapshot.GeneratorObservation?.GeneratedSourceCount == 0 &&
      zeroOutputSnapshot.GeneratorObservation!.SandboxRequestSha256 == sandboxRequest.RequestDigest,
    "a zero-output observer result must retain an explicit request and pre-generator digest marker");
PinnedRoslynCandidateInputs zeroOutputInputs = new(zeroOutputSnapshot.PrimarySourcePath,
    zeroOutputSnapshot.AssemblyName,
    zeroOutputSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroOutputSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroOutputSnapshot.Defines, positiveRequest.Configuration, zeroOutputSnapshot.TargetFramework,
    zeroOutputSnapshot.ProjectSha256, zeroOutputSnapshot.Coverage, zeroOutputSnapshot.CompileItemMode,
    generatedSources: [],
    generatorInputsDigest: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(zeroOutputSnapshot.GeneratorInputs!),
    generatorObservation: new PinnedRoslynGeneratorObservationV1(
        zeroOutputSnapshot.GeneratorObservation!.InputSnapshotSha256,
        zeroOutputSnapshot.GeneratorObservation.SandboxRequestSha256, 0,
        zeroOutputSnapshot.GeneratorObservation.Evidence, zeroOutputSnapshot.GeneratorObservation.Execution));
string zeroOutputDigest = zeroOutputInputs.ComputeInputsDigest(hlsToolchain);
byte[] zeroOutputCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(
    multiRootCompanionSet with { SnapshotSha256 = zeroOutputDigest });
byte[] zeroOutputRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorObservations,
    Snapshot = zeroOutputSnapshot,
    Companion = new(Sha(zeroOutputCompanion), Convert.ToBase64String(zeroOutputCompanion))
});
CSharpHlsRequestResultV2 zeroOutputRead = CSharpHlsRequestReaderV2.Read(
    zeroOutputRequest, Sha(zeroOutputRequest));
Check(zeroOutputRead.Status == "Ready" && zeroOutputRead.SnapshotDigest == zeroOutputDigest,
    $"request v8 must admit an explicit zero-output generator observation: status={zeroOutputRead.Status}, code={zeroOutputRead.Code}, message={zeroOutputRead.Message}");
var preObservationContext = new CSharpHlsSemanticRequestContextV1(
    CSharpHlsSemanticRequestFactoryV1.ContextSchema, positiveRequest.ProfileId, positiveRequest.Configuration,
    positiveRequest.Root, positiveRequest.Intent, positiveRequest.Target, positiveRequest.Toolchain,
    positiveRequest.SourceIdentity, Sha(companionJson), companionJson);
var observedCapture = projectCapture with { Snapshot = zeroOutputSnapshot };
byte[] observedCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(observedCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
byte[] preObservationContextBytes = JsonSerializer.SerializeToUtf8Bytes(preObservationContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
CSharpHlsSemanticContextBindingResultV1 reboundContext = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    observedCaptureBytes, Sha(observedCaptureBytes), preObservationContextBytes);
Check(reboundContext.Status == "Ready" && reboundContext.ContextBytes is { Length: > 0 } &&
      reboundContext.ContextSha256 == Sha(reboundContext.ContextBytes),
    $"Core companion binder must return a canonical context for the exact observed capture: {reboundContext.Code} {reboundContext.Message}");
var reboundContextModel = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(reboundContext.ContextBytes!,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
Check(CSharpHlsSemanticRequestFactoryV1.Create(observedCaptureBytes, Sha(observedCaptureBytes), reboundContextModel).Status == "Ready",
    "rebound companion context must pass the ordinary fail-closed semantic request factory");
var reorderedCapture = projectCapture with
{
    Snapshot = projectCapture.Snapshot with
    {
        Sources = projectCapture.Snapshot.Sources.Reverse().ToArray(),
        GeneratorInputs = capturedGeneratorInputs
    }
};
Check(reorderedCapture.Snapshot.Sources.Count > 1,
    "source-order regression fixture must include multiple captured compiler inputs");
RoslynGeneratorSandboxRequest reorderedGeneratorRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(reorderedCapture, generatorHostPins,
        out string reorderedInputSnapshotSha256);
CSharpHlsGeneratedSourceManifestV1 reorderedZeroManifest =
    CSharpHlsGeneratedSourceManifestV1.Create(reorderedInputSnapshotSha256, reorderedGeneratorRequest, []);
CSharpHlsSnapshotV1 reorderedObservedSnapshot = reorderedZeroManifest.AttachToSnapshot(
    reorderedCapture.Snapshot, reorderedCapture.Configuration, hlsToolchain, reorderedGeneratorRequest);
Check(reorderedObservedSnapshot.Sources.Select(source => source.Path)
        .SequenceEqual(reorderedCapture.Snapshot.Sources.Select(source => source.Path)),
    "generator attachment must preserve the exact capture source order used by the observer digest");
byte[] reorderedObservedCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(
    reorderedCapture with { Snapshot = reorderedObservedSnapshot },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
CSharpHlsSemanticContextBindingResultV1 reorderedBinding =
    CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(reorderedObservedCaptureBytes,
        Sha(reorderedObservedCaptureBytes), preObservationContextBytes);
Check(reorderedBinding.Status == "Ready",
    $"Core semantic factory must accept a zero-output observation after preserving capture source order: {reorderedBinding.Code} {reorderedBinding.Message}");
CSharpHlsSemanticContextBindingResultV1 refusedRebind = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    observedCaptureBytes, new string('0', 64), preObservationContextBytes);
Check(refusedRebind.Status == "Refused" && refusedRebind.Code == "CWHLS1001" && refusedRebind.ContextBytes is null,
    "Core companion binder must refuse a capture whose external SHA pin differs");
byte[] changedZeroObservationRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorObservations,
        Snapshot = zeroOutputSnapshot with
        {
            GeneratorObservation = zeroOutputSnapshot.GeneratorObservation! with
            { SandboxRequestSha256 = new string('f', 64) }
        },
        Companion = new(Sha(zeroOutputCompanion), Convert.ToBase64String(zeroOutputCompanion))
    });
Check(CSharpHlsRequestReaderV2.Read(changedZeroObservationRequest, Sha(changedZeroObservationRequest)).Status == "Refused",
    "request v8 must fail closed when a zero-output observation request digest differs from its companion-bound compiler digest");
string refusedAttachPath = Path.Combine(projectRoot, "attach-generated-refused.json");
TextWriter attachErrorOriginal = Console.Error;
using var attachError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int refusedAttachExit;
try
{
    Console.SetError(attachError);
    refusedAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
        "--capture", attachCapturePath, "--capture-sha256", Sha("altered"u8.ToArray()),
        "--request", attachRequestPath, "--request-sha256", Sha(attachRequestBytes),
        "--manifest", attachManifestPath, "--manifest-sha256", Sha(attachManifestBytes),
        "--output", refusedAttachPath]);
}
finally { Console.SetError(attachErrorOriginal); }
Check(refusedAttachExit == 2 && !File.Exists(refusedAttachPath) &&
      attachError.ToString().Contains("external SHA-256", StringComparison.Ordinal),
    "attach-generated CLI must refuse a capture that differs from its external SHA pin");
var malformedAttachCapture = attachCapture with { Snapshot = null! };
byte[] malformedAttachBytes = JsonSerializer.SerializeToUtf8Bytes(malformedAttachCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
string malformedAttachPath = Path.Combine(projectRoot, "attach-generated-malformed.json");
await File.WriteAllBytesAsync(malformedAttachPath, malformedAttachBytes);
string malformedAttachOutput = Path.Combine(projectRoot, "attach-generated-malformed-output.json");
TextWriter malformedAttachErrorOriginal = Console.Error;
using var malformedAttachError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int malformedAttachExit;
try
{
    Console.SetError(malformedAttachError);
    malformedAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
        "--capture", malformedAttachPath, "--capture-sha256", Sha(malformedAttachBytes),
        "--request", attachRequestPath, "--request-sha256", Sha(attachRequestBytes),
        "--manifest", attachManifestPath, "--manifest-sha256", Sha(attachManifestBytes),
        "--output", malformedAttachOutput]);
}
finally { Console.SetError(malformedAttachErrorOriginal); }
Check(malformedAttachExit == 2 && !File.Exists(malformedAttachOutput) &&
      malformedAttachError.ToString().Contains("complete supported SDK project capture", StringComparison.Ordinal),
    "attach-generated CLI must refuse a correctly pinned but incomplete capture envelope");
bool rejectedGeneratedManifestForWrongSnapshot = false;
try
{
    _ = (generatedManifest with { InputSnapshotSha256 = new string('c', 64) }).AttachToSnapshot(
        generatorSnapshot, positiveRequest.Configuration, hlsToolchain, sandboxRequest);
}
catch (InvalidDataException) { rejectedGeneratedManifestForWrongSnapshot = true; }
Check(rejectedGeneratedManifestForWrongSnapshot,
    "generated-source manifest attachment must independently match the exact pre-generator compilation digest");
RoslynSandboxBlob firstObserverSource = sandboxRequest.Sources[0];
byte[] changedObserverSourceBytes = [.. firstObserverSource.Bytes, 0x20];
RoslynSandboxBlob[] changedObserverSources = sandboxRequest.Sources.Select((source, index) => index == 0
    ? new RoslynSandboxBlob(source.SandboxRelativePath, changedObserverSourceBytes, Sha(changedObserverSourceBytes), source.VirtualPath)
    : source).ToArray();
var changedObserverRequest = new RoslynGeneratorSandboxRequest(sandboxRequest.Profile, changedObserverSources,
    sandboxRequest.References, sandboxRequest.Analyzers, sandboxRequest.AdditionalFiles,
    sandboxRequest.Roslyn, sandboxRequest.Runtime, sandboxRequest.Driver, sandboxRequest.Limits,
    sandboxRequest.AnalyzerConfigs, sandboxRequest.EmbeddedFiles);
bool rejectedObserverSourceMismatch = false;
try
{
    _ = (generatedManifest with { SandboxRequestSha256 = changedObserverRequest.RequestDigest }).AttachToSnapshot(
        generatorSnapshot, positiveRequest.Configuration, hlsToolchain, changedObserverRequest);
}
catch (InvalidDataException) { rejectedObserverSourceMismatch = true; }
Check(rejectedObserverSourceMismatch,
    "generated-source manifest attachment must refuse an observer request whose source bytes differ from the compiler snapshot");
var generatedPinnedInputs = new PinnedRoslynCandidateInputs(generatedSnapshot.PrimarySourcePath,
    generatedSnapshot.AssemblyName,
    generatedSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    generatedSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    generatedSnapshot.Defines, positiveRequest.Configuration, generatedSnapshot.TargetFramework,
    generatedSnapshot.ProjectSha256, generatedSnapshot.Coverage, generatedSnapshot.CompileItemMode,
    generatedSources: generatedSourceEntries.Select(entry => new PinnedRoslynGeneratedSourceV1(
        entry.Path, entry.HintName, entry.GeneratorTypeIdentity, entry.AnalyzerPath,
        entry.AnalyzerSha256, entry.Sha256, entry.InputSnapshotSha256,
        entry.SandboxRequestSha256, entry.Evidence, entry.Execution)).ToArray(),
    generatorInputsDigest: generatorInputsDigest);
string generatedSnapshotDigest = generatedPinnedInputs.ComputeInputsDigest(hlsToolchain);
byte[] generatedBoundCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet with
    { SnapshotSha256 = generatedSnapshotDigest });
var generatedRequest = positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithAnalyzerDependencies,
    Snapshot = generatedSnapshot,
    Companion = new(Sha(generatedBoundCompanion), Convert.ToBase64String(generatedBoundCompanion))
};
byte[] generatedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(generatedRequest);
CSharpHlsRequestResultV2 generatedRequestRead = CSharpHlsRequestReaderV2.Read(
    generatedRequestBytes, Sha(generatedRequestBytes));
Check(generatedRequestRead.Status == "Ready" && generatedRequestRead.SnapshotDigest == generatedSnapshotDigest &&
      generatedRequestRead.Inputs?.ComputeInputsDigest(hlsToolchain) == generatedSnapshotDigest,
    "request v6 must bind captured analyzer dependencies, generator inputs and generated-source lineage in its compiler snapshot digest");
var legacyRequestWithDependencies = generatedRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorInputs,
    Snapshot = generatedSnapshot with
    {
        GeneratorInputs = generatedSnapshot.GeneratorInputs! with
        {
            AnalyzerDependencies = packageAnalyzerInputs.AnalyzerDependencies
        }
    }
};
byte[] legacyRequestWithDependenciesBytes = CSharpHlsRequestReaderV2.SerializeCanonical(legacyRequestWithDependencies);
CSharpHlsRequestResultV2 legacyRequestWithDependenciesRead = CSharpHlsRequestReaderV2.Read(
    legacyRequestWithDependenciesBytes, Sha(legacyRequestWithDependenciesBytes));
Check(legacyRequestWithDependenciesRead.Status == "Refused" && legacyRequestWithDependenciesRead.Code == "CWHLS1018",
    "request v5 must refuse analyzer dependency rows instead of silently omitting them from its digest");
var staleGeneratorInputRequest = generatedRequest with
{
    Snapshot = generatedSnapshot with
    {
        GeneratorInputs = generatedSnapshot.GeneratorInputs! with
        {
            AdditionalFiles = generatedSnapshot.GeneratorInputs.AdditionalFiles.Select((input, index) => index == 0
                ? input with { Sha256 = new string('0', 64) }
                : input).ToArray()
        }
    }
};
byte[] staleGeneratorInputBytes = CSharpHlsRequestReaderV2.SerializeCanonical(staleGeneratorInputRequest);
Check(CSharpHlsRequestReaderV2.Read(staleGeneratorInputBytes, Sha(staleGeneratorInputBytes)).Status == "Refused",
    "request v5 must refuse captured generator-input bytes with a stale SHA-256");
var wrongGeneratedRequest = generatedRequest with
{
    Snapshot = generatedSnapshot with
    {
        GeneratedSources = [generatedSourceEntries.Single() with { InputSnapshotSha256 = new string('a', 64) }]
    }
};
byte[] wrongGeneratedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(wrongGeneratedRequest);
Check(CSharpHlsRequestReaderV2.Read(wrongGeneratedRequestBytes, Sha(wrongGeneratedRequestBytes)).Status == "Refused",
    "request v5 must reject generated-source lineage detached from the frozen sandbox input snapshot");
string generatedRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-generated-" + Guid.NewGuid().ToString("N") + ".json");
string generatedWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-generated-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(generatedWorkspace);
try
{
    await File.WriteAllBytesAsync(generatedRequestPath, generatedRequestBytes);
    TextWriter generatedOutputOriginal = Console.Out;
    using var generatedOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int generatedProducerExit;
    try
    {
        Console.SetOut(generatedOutput);
        generatedProducerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", generatedRequestPath,
            "--request-sha256", Sha(generatedRequestBytes), "--workspace", generatedWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
    }
    finally { Console.SetOut(generatedOutputOriginal); }
    Check(generatedProducerExit == 0,
        "request v4 must flow through the shared producer and publish: " + generatedOutput);
    using JsonDocument generatedReceipt = JsonDocument.Parse(generatedOutput.ToString());
    JsonElement generatedReceiptLineage = generatedReceipt.RootElement.GetProperty("receipt")
        .GetProperty("generatedSources").EnumerateArray().Single();
    Check(generatedReceiptLineage.GetProperty("path").GetString() == generatedSourceEntries.Single().Path &&
          generatedReceiptLineage.GetProperty("sha256").GetString() == generatedSourceEntries.Single().Sha256 &&
          generatedReceiptLineage.GetProperty("analyzerSha256").GetString() == generatedSourceEntries.Single().AnalyzerSha256 &&
          generatedReceiptLineage.GetProperty("inputSnapshotSha256").GetString() == generatedSourceEntries.Single().InputSnapshotSha256 &&
          generatedReceiptLineage.GetProperty("sandboxRequestSha256").GetString() == generatedSourceEntries.Single().SandboxRequestSha256 &&
          generatedReceiptLineage.GetProperty("evidence").GetString() == "StructuralOnly" &&
          generatedReceiptLineage.GetProperty("execution").GetString() == "NotEstablished",
        "bounded producer receipt must retain generated source, analyzer and sandbox-request lineage without upgrading trust");
    string generatedPublicationPath = generatedReceipt.RootElement.GetProperty("publication").GetString()!;
    using JsonDocument generatedPublication = JsonDocument.Parse(await File.ReadAllBytesAsync(generatedPublicationPath));
    JsonElement generatedArtifacts = generatedPublication.RootElement.GetProperty("artifacts");
    string generatedCapturedPath = Path.Combine(Path.GetDirectoryName(generatedPublicationPath)!,
        generatedArtifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-captured-sources")
            .GetProperty("relativePath").GetString()!);
    using JsonDocument generatedCaptured = JsonDocument.Parse(await File.ReadAllBytesAsync(generatedCapturedPath));
    JsonElement generatedInventoryArtifact = generatedArtifacts.EnumerateArray()
        .Single(a => a.GetProperty("id").GetString() == "csharp-hls-source-inventory");
    string generatedInventoryPath = Path.Combine(Path.GetDirectoryName(generatedPublicationPath)!,
        generatedInventoryArtifact.GetProperty("relativePath").GetString()!);
    using JsonDocument generatedInventory = JsonDocument.Parse(await File.ReadAllBytesAsync(generatedInventoryPath));
    JsonElement generatedIdentity = generatedInventory.RootElement.GetProperty("generatedSourceFiles").EnumerateArray().Single();
    Check(generatedIdentity.GetProperty("path").GetString() == generatedSourceEntries.Single().Path &&
          generatedIdentity.GetProperty("sha256").GetString() == generatedSourceEntries.Single().Sha256 &&
          generatedIdentity.GetProperty("generator").GetString() == generatedSourceEntries.Single().GeneratorTypeIdentity &&
          generatedCaptured.RootElement.GetProperty("generatedFiles").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == generatedSourceEntries.Single().Path &&
              Convert.FromBase64String(file.GetProperty("bytes").GetString()!).SequenceEqual(generatedBySandbox)) &&
          !generatedCaptured.RootElement.GetProperty("files").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == generatedSourceEntries.Single().Path),
        "Studio bundle must keep generated source identity and bytes in generatedSourceFiles/generatedFiles, separate from ordinary captured files");
}
finally
{
    if (File.Exists(generatedRequestPath)) File.Delete(generatedRequestPath);
    if (Environment.GetEnvironmentVariable("CWINT05_KEEP_GENERATED_PUBLICATION") == "1")
        Console.WriteLine("KEPT C# HLS generated-source publication: " + Path.Combine(generatedWorkspace, "studio.project.json"));
    else if (Directory.Exists(generatedWorkspace)) Directory.Delete(generatedWorkspace, recursive: true);
}
// Studio is a Windows host in this consumer fixture. Preserve the captured bytes and
// graph identity while pinning the display roots to the host's path syntax.
var graphSnapshot = projectGraphCapture.Snapshot with
{
    SourceRoot = @"C:\cw-hls\graph-fixture",
    GeneratorInputs = null,
    ProjectReferences = projectGraphCapture.Snapshot.ProjectReferences!.Select(node => node with
    {
        SourceRoot = @"C:\cw-hls\graph-fixture\child",
        GeneratorInputs = null
    }).ToArray()
};
var graphChild = graphSnapshot.ProjectReferences!.Single();
PinnedRoslynProjectNodeV1 graphChildInput = new(graphChild.ProjectId, graphChild.AssemblyName,
    graphChild.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphChild.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphChild.Defines, projectSha256: graphChild.ProjectSha256, targetFramework: graphChild.TargetFramework,
    configuration: graphChild.Configuration);
var graphInputs = new PinnedRoslynCandidateInputs(graphSnapshot.PrimarySourcePath, graphSnapshot.AssemblyName,
    graphSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphSnapshot.Defines, projectGraphCapture.Configuration, graphSnapshot.TargetFramework,
    graphSnapshot.ProjectSha256, graphSnapshot.Coverage, graphSnapshot.CompileItemMode, [graphChildInput]);
string graphSnapshotDigest = graphInputs.ComputeInputsDigest(hlsToolchain);
int graphRootDeclarationStart = graphRootSourceText.IndexOf("public static uint Add", StringComparison.Ordinal);
int graphRootDeclarationLength = graphRootSourceText.IndexOf(';', graphRootDeclarationStart) - graphRootDeclarationStart + 1;
string graphChildSourceText = Encoding.UTF8.GetString(Convert.FromBase64String(graphChild.Sources.Single().Base64));
int graphChildDeclarationStart = graphChildSourceText.IndexOf("public static uint Add", StringComparison.Ordinal);
int graphChildDeclarationLength = graphChildSourceText.IndexOf(';', graphChildDeclarationStart) - graphChildDeclarationStart + 1;
var graphCompanionSet = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, graphSnapshotDigest,
    [
        new("hls-graph-add", "GraphRoot", "GraphRoot.cs", Sha(Encoding.UTF8.GetBytes(graphRootSourceText)),
            graphRootDeclarationStart, graphRootDeclarationLength, "GraphRoot.Logic", "Add", "method", 0,
            ["System.UInt32", "System.UInt32"], "System.UInt32", "hls_graph_add", "hls-graph-add", 32, "unsigned", "wrap", 0, 1),
        new("hls-child-add", "HlsChild", "project/" + graphChild.ProjectId + "/Helper.cs",
            graphChild.Sources.Single().Sha256, graphChildDeclarationStart, graphChildDeclarationLength,
            "HlsChild.Helper", "Add", "method", 0, ["System.UInt32", "System.UInt32"], "System.UInt32",
            "hls_child_add", "hls-child-add", 32, "unsigned", "wrap", 0, 1)
    ]);
byte[] graphCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet);
var graphRequest = positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectGraph,
    Snapshot = graphSnapshot,
    Root = new CSharpHlsRootSelectorV1("GraphRoot.Logic", "Add", ["System.UInt32", "System.UInt32"], "System.UInt32"),
    Intent = new CSharpHlsIntentV1("hls_graph_add", "hls-graph-add", 32, "unsigned"),
    Companion = new(Sha(graphCompanionBytes), Convert.ToBase64String(graphCompanionBytes))
};
byte[] graphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest);
CSharpHlsRequestResultV2 graphRequestRead = CSharpHlsRequestReaderV2.Read(graphRequestBytes, Sha(graphRequestBytes));
Check(graphRequestRead.Status == "Ready" && graphRequestRead.Inputs?.HasProjectReferences == true &&
      graphRequestRead.SnapshotDigest == graphSnapshotDigest &&
      graphRequestRead.Inputs.CompileProjectGraph().Root.ReferencedAssemblyNames.Any(a => a.Name == "HlsChild"),
    $"versioned request graph failed: status={graphRequestRead.Status}, code={graphRequestRead.Code}, message={graphRequestRead.Message}, digest={graphRequestRead.SnapshotDigest}, expected={graphSnapshotDigest}");
var graphWithNodeInputsSnapshot = graphWithInputsCapture.Snapshot with
{
    SourceRoot = @"C:\cw-hls\graph-fixture-inputs",
    GeneratedSources = [],
    ProjectReferences = graphWithInputsCapture.Snapshot.ProjectReferences!.Select(node => node with
    {
        SourceRoot = @"C:\cw-hls\graph-fixture-inputs\child",
        GeneratedSources = []
    }).ToArray()
};
CSharpHlsProjectNodeSnapshotV1 graphWithNodeInputsChild = graphWithNodeInputsSnapshot.ProjectReferences!.Single();
string childGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(
    graphWithNodeInputsChild.GeneratorInputs!);
PinnedRoslynProjectNodeV1 graphWithNodeInputsChildPinned = new(graphWithNodeInputsChild.ProjectId,
    graphWithNodeInputsChild.AssemblyName,
    graphWithNodeInputsChild.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsChild.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsChild.Defines, projectSha256: graphWithNodeInputsChild.ProjectSha256,
    targetFramework: graphWithNodeInputsChild.TargetFramework, configuration: graphWithNodeInputsChild.Configuration,
    generatorInputsSha256: childGeneratorInputsDigest);
string rootGraphGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(
    graphWithNodeInputsSnapshot.GeneratorInputs!);
PinnedRoslynCandidateInputs graphWithNodeInputs = new(graphWithNodeInputsSnapshot.PrimarySourcePath,
    graphWithNodeInputsSnapshot.AssemblyName,
    graphWithNodeInputsSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsSnapshot.Defines, "Debug", graphWithNodeInputsSnapshot.TargetFramework,
    graphWithNodeInputsSnapshot.ProjectSha256, graphWithNodeInputsSnapshot.Coverage,
    graphWithNodeInputsSnapshot.CompileItemMode, [graphWithNodeInputsChildPinned], [], rootGraphGeneratorInputsDigest);
string graphWithNodeInputsDigest = graphWithNodeInputs.ComputeInputsDigest(hlsToolchain);
byte[] graphWithNodeCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = graphWithNodeInputsDigest
});
byte[] graphWithNodeRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectNodeGeneratorInputs,
    Snapshot = graphWithNodeInputsSnapshot,
    Companion = new(Sha(graphWithNodeCompanionBytes), Convert.ToBase64String(graphWithNodeCompanionBytes))
});
CSharpHlsRequestResultV2 graphWithNodeInputsRead = CSharpHlsRequestReaderV2.Read(
    graphWithNodeRequestBytes, Sha(graphWithNodeRequestBytes));
Check(graphWithNodeInputsRead.Status == "Ready" &&
      graphWithNodeInputsRead.SnapshotDigest == graphWithNodeInputsDigest &&
      graphWithNodeInputsRead.Inputs?.ComputeInputsDigest(hlsToolchain) == graphWithNodeInputsDigest,
    $"request v7 must bind per-node generator inputs: status={graphWithNodeInputsRead.Status}, code={graphWithNodeInputsRead.Code}, message={graphWithNodeInputsRead.Message}");
byte[] projectGeneratorImage = BuildFixtureGeneratorImage();
var perNodeGeneratorInputs = graphWithNodeInputsChild.GeneratorInputs! with
{
    Analyzers = [new CSharpHlsSnapshotFileV1("analyzers/project/Fixture.Generator.dll",
        Sha(projectGeneratorImage), Convert.ToBase64String(projectGeneratorImage))],
    AnalyzerDependencies = []
};
CSharpHlsGeneratorInputCaptureV1 nonGeneratorChildInputs = graphWithNodeInputsChild.GeneratorInputs! with
{
    Analyzers = [],
    AnalyzerDependencies = []
};
CSharpHlsProjectNodeSnapshotV1 generatorLeafNode = graphWithNodeInputsChild with
{
    GeneratorInputs = perNodeGeneratorInputs,
    GeneratedSources = []
};
CSharpHlsProjectCaptureResultV1 generatorGraphCapture = graphWithInputsCapture with
{
    Snapshot = graphWithNodeInputsSnapshot with { ProjectReferences = [generatorLeafNode] }
};
var nestedGeneratorCapture = generatorGraphCapture with
{
    Snapshot = generatorGraphCapture.Snapshot with
    {
        ProjectReferences = [generatorLeafNode with
        {
            ProjectReferences = [generatorLeafNode with
            {
                ProjectId = "p-grandchild", AssemblyName = "HlsGrandchild",
                GeneratorInputs = nonGeneratorChildInputs
            }]
        }]
    }
};
RoslynGeneratorSandboxRequest nonLeafGeneratorRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.CreateForProjectNode(
        nestedGeneratorCapture, generatorHostPins, generatorLeafNode.ProjectId);
Check(nonLeafGeneratorRequest.References.Any(reference =>
        reference.SandboxRelativePath == "references/project-references/p-grandchild.dll"),
    "per-node generator-request must pin the deterministic emitted metadata image for each direct ProjectReference");
byte[] generatorGraphCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(generatorGraphCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
string generatorGraphCapturePath = Path.Combine(projectRoot, "project-graph-generator-capture.json");
await File.WriteAllBytesAsync(generatorGraphCapturePath, generatorGraphCaptureBytes);
string leafRequestDocumentPath = Path.Combine(projectRoot, "project-graph-leaf-generator-request.json");
TextWriter leafRequestOutputOriginal = Console.Out;
using var leafRequestOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int leafRequestExit;
try
{
    Console.SetOut(leafRequestOutput);
    leafRequestExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "generator-request",
        "--capture", generatorGraphCapturePath, "--capture-sha256", Sha(generatorGraphCaptureBytes),
        "--pins", generatorPinsPath, "--output", leafRequestDocumentPath,
        "--project-id", generatorLeafNode.ProjectId]);
}
finally { Console.SetOut(leafRequestOutputOriginal); }
Check(leafRequestExit == 0 && File.Exists(leafRequestDocumentPath),
    "generator-request must create an exact frozen request for a selected dependency-free ProjectReference leaf");
byte[] leafRequestDocument = await File.ReadAllBytesAsync(leafRequestDocumentPath);
RoslynGeneratorSandboxRequest leafGeneratorRequest = RoslynGeneratorSandboxRequestJsonV2.Read(
    leafRequestDocument, Sha(leafRequestDocument));
string leafGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs);
PinnedRoslynCandidateInputs leafGeneratorInputs = new(generatorLeafNode.Sources[0].Path,
    generatorLeafNode.AssemblyName,
    generatorLeafNode.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    generatorLeafNode.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    generatorLeafNode.Defines, generatorLeafNode.Configuration, generatorLeafNode.TargetFramework,
    generatorLeafNode.ProjectSha256, "ProjectEvaluated", generatorLeafNode.CompileItemMode,
    generatorInputsDigest: leafGeneratorInputsDigest);
string leafInputSnapshotDigest = leafGeneratorInputs.ComputeInputsDigest(hlsToolchain);
byte[] leafGeneratedBytes = Encoding.UTF8.GetBytes("namespace HlsChild.Generated { public sealed class G { } }");
RoslynGeneratedSource leafSandboxOutput = new(sandboxOutput.HintName, leafGeneratedBytes, Sha(leafGeneratedBytes),
    sandboxOutput.GeneratorTypeIdentity, leafGeneratorRequest.Analyzers.Single().SandboxRelativePath,
    leafGeneratorRequest.Analyzers.Single().Sha256);
CSharpHlsGeneratedSourceManifestV1 leafManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    leafInputSnapshotDigest, leafGeneratorRequest, [leafSandboxOutput]);
CSharpHlsProjectNodeSnapshotV1 nestedTarget = nestedGeneratorCapture.Snapshot.ProjectReferences!.Single();
PinnedRoslynProjectNodeV1 nestedDependency = new(
    nestedTarget.ProjectReferences.Single().ProjectId,
    nestedTarget.ProjectReferences.Single().AssemblyName,
    nestedTarget.ProjectReferences.Single().Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    nestedTarget.ProjectReferences.Single().MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    nestedTarget.ProjectReferences.Single().Defines, projectSha256: nestedTarget.ProjectReferences.Single().ProjectSha256,
    targetFramework: nestedTarget.ProjectReferences.Single().TargetFramework,
    configuration: nestedTarget.ProjectReferences.Single().Configuration,
    generatorInputsSha256: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(
        nestedTarget.ProjectReferences.Single().GeneratorInputs!),
    compileItemMode: nestedTarget.ProjectReferences.Single().CompileItemMode);
string nestedGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(nestedTarget.GeneratorInputs!);
PinnedRoslynCandidateInputs nestedGraphInputs = new(nestedTarget.Sources[0].Path, nestedTarget.AssemblyName,
    nestedTarget.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    nestedTarget.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    nestedTarget.Defines, nestedTarget.Configuration, nestedTarget.TargetFramework, nestedTarget.ProjectSha256,
    "ProjectEvaluated", nestedTarget.CompileItemMode, [nestedDependency], generatorInputsDigest: nestedGeneratorInputsDigest);
string nestedInputSnapshotDigest = nestedGraphInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsGeneratedSourceManifestV1 nestedManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    nestedInputSnapshotDigest, nonLeafGeneratorRequest, [leafSandboxOutput]);
CSharpHlsSnapshotV1 attachedNestedGraph = nestedManifest.AttachToProjectNode(
    nestedGeneratorCapture.Snapshot, nestedTarget.ProjectId, hlsToolchain, nonLeafGeneratorRequest);
Check(attachedNestedGraph.ProjectReferences!.Single().GeneratedSources?.Single().InputSnapshotSha256 == nestedInputSnapshotDigest,
    "per-node attachment must verify the same emitted dependency graph digest used by a non-leaf generator request");

// The root compilation may itself contain analyzers while also referencing source projects.
// Freeze those emitted project images in the observer request and bind the same graph digest
// when generated output is attached to the root capture.
CSharpHlsProjectCaptureResultV1 rootGeneratorGraphCapture = generatorGraphCapture with
{
    Snapshot = graphWithNodeInputsSnapshot with
    {
        GeneratorInputs = perNodeGeneratorInputs,
        ProjectReferences = [graphWithNodeInputsChild with { GeneratorInputs = nonGeneratorChildInputs }]
    }
};
RoslynGeneratorSandboxRequest rootGraphGeneratorRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(rootGeneratorGraphCapture, generatorHostPins);
Check(rootGraphGeneratorRequest.References.Any(reference =>
        reference.SandboxRelativePath == "references/project-references/" + generatorLeafNode.ProjectId + ".dll") &&
      rootGraphGeneratorRequest.Analyzers.Single().Sha256 == perNodeGeneratorInputs.Analyzers.Single().Sha256,
    "root generator request must bind the emitted ProjectReference image and exact root analyzer bytes");
var rootGeneratorGraphDependency = rootGeneratorGraphCapture.Snapshot.ProjectReferences!.Single();
PinnedRoslynProjectNodeV1 rootGeneratorGraphChildPinned = new(rootGeneratorGraphDependency.ProjectId,
    rootGeneratorGraphDependency.AssemblyName,
    rootGeneratorGraphDependency.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphDependency.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphDependency.Defines, projectSha256: rootGeneratorGraphDependency.ProjectSha256,
    targetFramework: rootGeneratorGraphDependency.TargetFramework,
    configuration: rootGeneratorGraphDependency.Configuration,
    generatorInputsSha256: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(nonGeneratorChildInputs),
    compileItemMode: rootGeneratorGraphDependency.CompileItemMode);
PinnedRoslynCandidateInputs rootGeneratorGraphInputs = new(
    rootGeneratorGraphCapture.Snapshot.PrimarySourcePath, rootGeneratorGraphCapture.Snapshot.AssemblyName,
    rootGeneratorGraphCapture.Snapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphCapture.Snapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphCapture.Snapshot.Defines, rootGeneratorGraphCapture.Configuration,
    rootGeneratorGraphCapture.Snapshot.TargetFramework, rootGeneratorGraphCapture.Snapshot.ProjectSha256,
    rootGeneratorGraphCapture.Snapshot.Coverage, rootGeneratorGraphCapture.Snapshot.CompileItemMode,
    [rootGeneratorGraphChildPinned], generatorInputsDigest: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
string rootGeneratorGraphDigest = rootGeneratorGraphInputs.ComputeInputsDigest(hlsToolchain);
byte[] rootGeneratedBytes = Encoding.UTF8.GetBytes("namespace Root.Generated { public sealed class Generated { } }");
RoslynGeneratedSource rootSandboxOutput = new("Root.Generated.g.cs",
    rootGeneratedBytes, Sha(rootGeneratedBytes), sandboxOutput.GeneratorTypeIdentity,
    rootGraphGeneratorRequest.Analyzers.Single().SandboxRelativePath,
    rootGraphGeneratorRequest.Analyzers.Single().Sha256);
CSharpHlsGeneratedSourceManifestV1 rootGraphManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    rootGeneratorGraphDigest, rootGraphGeneratorRequest, [rootSandboxOutput]);
CSharpHlsSnapshotV1 attachedRootGeneratorGraph = rootGraphManifest.AttachToSnapshot(
    rootGeneratorGraphCapture.Snapshot, rootGeneratorGraphCapture.Configuration, hlsToolchain,
    rootGraphGeneratorRequest);
Check(attachedRootGeneratorGraph.GeneratedSources?.Single().InputSnapshotSha256 == rootGeneratorGraphDigest &&
      attachedRootGeneratorGraph.Sources.Any(source => source.Path == rootGraphManifest.Sources.Single().Path) &&
      attachedRootGeneratorGraph.ProjectReferences?.Single().Sources.SequenceEqual(rootGeneratorGraphDependency.Sources) == true,
    "root generator attachment must retain root lineage and leave referenced project bytes unchanged");
bool refusedRepeatedRootObserver = false;
try
{
    _ = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(rootGeneratorGraphCapture with
    {
        Snapshot = attachedRootGeneratorGraph
    }, generatorHostPins);
}
catch (InvalidDataException) { refusedRepeatedRootObserver = true; }
Check(refusedRepeatedRootObserver,
    "generator-request must refuse a root compilation whose observation is already attached");
bool refusedStaleRootGraphAttachment = false;
try
{
    CSharpHlsProjectNodeSnapshotV1 changedRootDependency = rootGeneratorGraphDependency with
    {
        Sources = [generatorLeafNode.Sources[0] with
        {
            Base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("namespace HlsChild { public static class Helper { public static uint Add(uint a, uint b) => a + b + 1; } }")),
            Sha256 = Sha(Encoding.UTF8.GetBytes("namespace HlsChild { public static class Helper { public static uint Add(uint a, uint b) => a + b + 1; } }"))
        }]
    };
    _ = rootGraphManifest.AttachToSnapshot(rootGeneratorGraphCapture.Snapshot with
    {
        ProjectReferences = [changedRootDependency]
    }, rootGeneratorGraphCapture.Configuration, hlsToolchain, rootGraphGeneratorRequest);
}
catch (Exception ex) when (ex is InvalidDataException or ArgumentException) { refusedStaleRootGraphAttachment = true; }
Check(refusedStaleRootGraphAttachment,
    "root generator attachment must refuse when a ProjectReference source changes after the frozen observer request");
bool refusedUnobservedDependencyGenerator = false;
try
{
    _ = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(generatorGraphCapture with
    {
        Snapshot = generatorGraphCapture.Snapshot with { GeneratorInputs = perNodeGeneratorInputs }
    }, generatorHostPins);
}
catch (InvalidDataException) { refusedUnobservedDependencyGenerator = true; }
Check(refusedUnobservedDependencyGenerator,
    "root generator request must refuse a ProjectReference generator whose generated-source observation is missing");

byte[] nestedCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(nestedGeneratorCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
string nestedCapturePath = Path.Combine(projectRoot, "project-graph-nested-generator-capture.json");
await File.WriteAllBytesAsync(nestedCapturePath, nestedCaptureBytes);
byte[] nestedRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(nonLeafGeneratorRequest);
string nestedRequestPath = Path.Combine(projectRoot, "project-graph-nested-generator-request.json");
await File.WriteAllBytesAsync(nestedRequestPath, nestedRequestBytes);
byte[] nestedManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(nestedManifest);
string nestedManifestPath = Path.Combine(projectRoot, "project-graph-nested-generated-manifest.json");
await File.WriteAllBytesAsync(nestedManifestPath, nestedManifestBytes);
string nestedAttachedCapturePath = Path.Combine(projectRoot, "project-graph-nested-attached-capture.json");
int attachNestedExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
    "--capture", nestedCapturePath, "--capture-sha256", Sha(nestedCaptureBytes),
    "--request", nestedRequestPath, "--request-sha256", Sha(nestedRequestBytes),
    "--manifest", nestedManifestPath, "--manifest-sha256", Sha(nestedManifestBytes),
    "--output", nestedAttachedCapturePath, "--project-id", nestedTarget.ProjectId]);
Check(attachNestedExit == 0 && File.Exists(nestedAttachedCapturePath),
    "attach-generated CLI must accept a matching observer manifest for a non-leaf ProjectReference node");
bool refusedChangedLeafInputs = false;
try
{
    CSharpHlsProjectNodeSnapshotV1 changedLeaf = generatorLeafNode with
    {
        Sources = [generatorLeafNode.Sources[0] with { Sha256 = new string('d', 64) }]
    };
    _ = leafManifest.AttachToProjectNode(generatorGraphCapture.Snapshot with { ProjectReferences = [changedLeaf] },
        generatorLeafNode.ProjectId, hlsToolchain, leafGeneratorRequest);
}
catch (Exception ex) when (ex is InvalidDataException or ArgumentException) { refusedChangedLeafInputs = true; }
Check(refusedChangedLeafInputs,
    "per-node attachment must refuse when the owning project source SHA differs from the manifest's frozen observer inputs");
byte[] leafManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(leafManifest);
string leafManifestPath = Path.Combine(projectRoot, "project-graph-leaf-generated-manifest.json");
await File.WriteAllBytesAsync(leafManifestPath, leafManifestBytes);
string attachedGraphCapturePath = Path.Combine(projectRoot, "project-graph-leaf-attached-capture.json");
int attachLeafExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
    "--capture", generatorGraphCapturePath, "--capture-sha256", Sha(generatorGraphCaptureBytes),
    "--request", leafRequestDocumentPath, "--request-sha256", Sha(leafRequestDocument),
    "--manifest", leafManifestPath, "--manifest-sha256", Sha(leafManifestBytes),
    "--output", attachedGraphCapturePath, "--project-id", generatorLeafNode.ProjectId]);
Check(attachLeafExit == 0 && File.Exists(attachedGraphCapturePath),
    "attach-generated must bind observed output to the selected ProjectReference leaf");
CSharpHlsProjectCaptureResultV1 attachedGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(attachedGraphCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 attachedLeaf = attachedGraphCapture.Snapshot.ProjectReferences!.Single();
Check(attachedLeaf.GeneratedSources?.Single().InputSnapshotSha256 == leafInputSnapshotDigest &&
      attachedLeaf.Sources.Any(source => source.Path == leafManifest.Sources.Single().Path &&
          source.Sha256 == leafManifest.Sources.Single().Sha256),
    "per-node attachment must preserve generated bytes and bind them to the leaf pre-generator snapshot digest");
PinnedRoslynProjectNodeV1 attachedPinnedLeaf = new(attachedLeaf.ProjectId, attachedLeaf.AssemblyName,
    attachedLeaf.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    attachedLeaf.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(), attachedLeaf.Defines,
    projectSha256: attachedLeaf.ProjectSha256, targetFramework: attachedLeaf.TargetFramework,
    configuration: attachedLeaf.Configuration,
    generatedSources: attachedLeaf.GeneratedSources!.Select(row => new PinnedRoslynGeneratedSourceV1(
        row.Path, row.HintName, row.GeneratorTypeIdentity, row.AnalyzerPath, row.AnalyzerSha256,
        row.Sha256, row.InputSnapshotSha256, row.SandboxRequestSha256, row.Evidence, row.Execution)).ToArray(),
    generatorInputsSha256: leafGeneratorInputsDigest, compileItemMode: attachedLeaf.CompileItemMode);
var rootGeneratorGraphWithChildCapture = rootGeneratorGraphCapture with
{
    Snapshot = rootGeneratorGraphCapture.Snapshot with
    {
        ProjectReferences = attachedGraphCapture.Snapshot.ProjectReferences
    }
};
RoslynGeneratorSandboxRequest combinedRootGeneratorRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(rootGeneratorGraphWithChildCapture,
        generatorHostPins);
byte[] combinedRootGeneratedBytes = Encoding.UTF8.GetBytes(
    "namespace Root.Generated { public sealed class FromCombinedGraph { } }");
RoslynGeneratedSource combinedRootSandboxOutput = new("CombinedRoot.Generated.g.cs",
    combinedRootGeneratedBytes, Sha(combinedRootGeneratedBytes), sandboxOutput.GeneratorTypeIdentity,
    combinedRootGeneratorRequest.Analyzers.Single().SandboxRelativePath,
    combinedRootGeneratorRequest.Analyzers.Single().Sha256);
PinnedRoslynCandidateInputs combinedRootPreGeneratorInputs = new(
    rootGeneratorGraphWithChildCapture.Snapshot.PrimarySourcePath,
    rootGeneratorGraphWithChildCapture.Snapshot.AssemblyName,
    rootGeneratorGraphWithChildCapture.Snapshot.Sources.Select(file =>
        (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphWithChildCapture.Snapshot.MetadataReferences.Select(file =>
        (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    rootGeneratorGraphWithChildCapture.Snapshot.Defines, rootGeneratorGraphWithChildCapture.Configuration,
    rootGeneratorGraphWithChildCapture.Snapshot.TargetFramework,
    rootGeneratorGraphWithChildCapture.Snapshot.ProjectSha256,
    rootGeneratorGraphWithChildCapture.Snapshot.Coverage,
    rootGeneratorGraphWithChildCapture.Snapshot.CompileItemMode, [attachedPinnedLeaf],
    generatorInputsDigest: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
string combinedRootPreGeneratorDigest = combinedRootPreGeneratorInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsGeneratedSourceManifestV1 combinedRootManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    combinedRootPreGeneratorDigest, combinedRootGeneratorRequest, [combinedRootSandboxOutput]);
var canonicalCaptureJson = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = false,
    WriteIndented = false
};
byte[] combinedRootCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(rootGeneratorGraphWithChildCapture, canonicalCaptureJson);
byte[] combinedRootRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(combinedRootGeneratorRequest);
byte[] combinedRootManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(combinedRootManifest);
string combinedRootCapturePath = Path.Combine(projectRoot, "root-project-graph-generator-capture.json");
string combinedRootRequestPath = Path.Combine(projectRoot, "root-project-graph-generator-request.json");
string combinedRootManifestPath = Path.Combine(projectRoot, "root-project-graph-generator-manifest.json");
string combinedRootAttachedPath = Path.Combine(projectRoot, "root-project-graph-generator-attached-capture.json");
await File.WriteAllBytesAsync(combinedRootCapturePath, combinedRootCaptureBytes);
await File.WriteAllBytesAsync(combinedRootRequestPath, combinedRootRequestBytes);
await File.WriteAllBytesAsync(combinedRootManifestPath, combinedRootManifestBytes);
TextWriter combinedRootAttachOutputOriginal = Console.Out;
using var combinedRootAttachOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int combinedRootAttachExit;
try
{
    Console.SetOut(combinedRootAttachOutput);
    combinedRootAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
        "--capture", combinedRootCapturePath, "--capture-sha256", Sha(combinedRootCaptureBytes),
        "--request", combinedRootRequestPath, "--request-sha256", Sha(combinedRootRequestBytes),
        "--manifest", combinedRootManifestPath, "--manifest-sha256", Sha(combinedRootManifestBytes),
        "--output", combinedRootAttachedPath]);
}
finally { Console.SetOut(combinedRootAttachOutputOriginal); }
Check(combinedRootAttachExit == 0 && File.Exists(combinedRootAttachedPath) &&
      combinedRootAttachOutput.ToString().Contains("\"generatedSourceCount\":1", StringComparison.Ordinal),
    "attach-generated CLI must attach a root observer manifest over a graph with an observed ProjectReference: " +
    combinedRootAttachOutput);
CSharpHlsProjectCaptureResultV1 combinedRootAttachedCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(combinedRootAttachedPath), captureReadOptions)!;
CSharpHlsSnapshotV1 combinedRootAttachedSnapshot = combinedRootAttachedCapture.Snapshot;
Check(combinedRootAttachedSnapshot.GeneratedSources?.Single().InputSnapshotSha256 == combinedRootPreGeneratorDigest &&
      combinedRootAttachedSnapshot.ProjectReferences?.Single().GeneratedSources?.Single().Sha256 == leafManifest.Sources.Single().Sha256,
    "root CLI attachment must retain the already observed ProjectReference lineage and bind its own manifest");
PinnedRoslynGeneratedSourceV1[] combinedRootGeneratedRows = combinedRootManifest.ToSnapshotEntries().Select(row =>
    new PinnedRoslynGeneratedSourceV1(row.Path, row.HintName, row.GeneratorTypeIdentity,
        row.AnalyzerPath, row.AnalyzerSha256, row.Sha256, row.InputSnapshotSha256,
        row.SandboxRequestSha256, row.Evidence, row.Execution)).ToArray();
PinnedRoslynCandidateInputs attachedGraphInputs = new(combinedRootAttachedSnapshot.PrimarySourcePath,
    combinedRootAttachedSnapshot.AssemblyName,
    combinedRootAttachedSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.Defines, "Debug", combinedRootAttachedSnapshot.TargetFramework,
    combinedRootAttachedSnapshot.ProjectSha256, combinedRootAttachedSnapshot.Coverage,
    combinedRootAttachedSnapshot.CompileItemMode, [attachedPinnedLeaf], combinedRootGeneratedRows,
    CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
string attachedGraphDigest = attachedGraphInputs.ComputeInputsDigest(hlsToolchain);
string attachedLeafPath = "project/" + generatorLeafNode.ProjectId + "/" + generatorLeafNode.Sources.Single().Path;
CSharpHlsCompanionRootV1 attachedChildRoot = graphCompanionSet.Roots.Single(root => root.RootId == "hls-child-add") with
{
    SourcePath = attachedLeafPath,
    SourceSha256 = generatorLeafNode.Sources.Single().Sha256
};
byte[] attachedGraphCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = attachedGraphDigest,
    Roots = graphCompanionSet.Roots.Select(root => root.RootId == "hls-child-add" ? attachedChildRoot : root).ToArray()
});
byte[] attachedGraphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectNodeGeneratorInputs,
    Snapshot = combinedRootAttachedSnapshot with { SourceRoot = graphWithNodeInputsSnapshot.SourceRoot },
    Companion = new(Sha(attachedGraphCompanionBytes), Convert.ToBase64String(attachedGraphCompanionBytes))
});
CSharpHlsRequestResultV2 attachedGraphRequestRead = CSharpHlsRequestReaderV2.Read(
    attachedGraphRequestBytes, Sha(attachedGraphRequestBytes));
Check(attachedGraphRequestRead.Status == "Ready" && attachedGraphRequestRead.SnapshotDigest == attachedGraphDigest &&
      attachedGraphRequestRead.Inputs?.CompileProjectGraph().Nodes.Count == 2,
    $"request v7 must admit a leaf generated-source lineage after node attachment: status={attachedGraphRequestRead.Status}, code={attachedGraphRequestRead.Code}, message={attachedGraphRequestRead.Message}; primary={combinedRootAttachedSnapshot.PrimarySourcePath}; sources={string.Join(",", combinedRootAttachedSnapshot.Sources.Select(source => source.Path))}");

CSharpHlsGeneratedSourceManifestV1 zeroLeafManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    leafInputSnapshotDigest, leafGeneratorRequest, []);
byte[] zeroLeafManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(zeroLeafManifest);
string zeroLeafManifestPath = Path.Combine(projectRoot, "project-graph-leaf-zero-manifest.json");
string zeroLeafAttachedPath = Path.Combine(projectRoot, "project-graph-leaf-zero-attached-capture.json");
await File.WriteAllBytesAsync(zeroLeafManifestPath, zeroLeafManifestBytes);
TextWriter zeroLeafAttachOutputOriginal = Console.Out;
using var zeroLeafAttachOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int zeroLeafAttachExit;
try
{
    Console.SetOut(zeroLeafAttachOutput);
    zeroLeafAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-generated",
        "--capture", generatorGraphCapturePath, "--capture-sha256", Sha(generatorGraphCaptureBytes),
        "--request", leafRequestDocumentPath, "--request-sha256", Sha(leafRequestDocument),
        "--manifest", zeroLeafManifestPath, "--manifest-sha256", Sha(zeroLeafManifestBytes),
        "--output", zeroLeafAttachedPath, "--project-id", generatorLeafNode.ProjectId]);
}
finally { Console.SetOut(zeroLeafAttachOutputOriginal); }
Check(zeroLeafAttachExit == 0 && File.Exists(zeroLeafAttachedPath) &&
      zeroLeafAttachOutput.ToString().Contains("\"generatedSourceCount\":0", StringComparison.Ordinal),
    "attach-generated CLI must preserve a zero-output ProjectReference observer result: " + zeroLeafAttachOutput);
CSharpHlsProjectCaptureResultV1 zeroLeafAttachedCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(zeroLeafAttachedPath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 zeroObservedLeaf = zeroLeafAttachedCapture.Snapshot.ProjectReferences!.Single();
 CSharpHlsGeneratorObservationV1 zeroLeafObservation = zeroObservedLeaf.GeneratorObservation!;
Check(zeroLeafObservation is { GeneratedSourceCount: 0, Evidence: "StructuralOnly", Execution: "NotEstablished" } &&
      zeroLeafObservation.InputSnapshotSha256 == leafInputSnapshotDigest &&
      zeroLeafObservation.SandboxRequestSha256 == leafGeneratorRequest.RequestDigest &&
      zeroObservedLeaf.Sources.SequenceEqual(generatorLeafNode.Sources),
    "zero-output ProjectReference observation must bind its pre-generator digest and request without adding source bytes");
var zeroObservedLeafPinned = new PinnedRoslynProjectNodeV1(zeroObservedLeaf.ProjectId,
    zeroObservedLeaf.AssemblyName,
    zeroObservedLeaf.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroObservedLeaf.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(), zeroObservedLeaf.Defines,
    projectSha256: zeroObservedLeaf.ProjectSha256, targetFramework: zeroObservedLeaf.TargetFramework,
    configuration: zeroObservedLeaf.Configuration, generatorInputsSha256: leafGeneratorInputsDigest,
    compileItemMode: zeroObservedLeaf.CompileItemMode,
    generatorObservation: new(zeroLeafObservation.InputSnapshotSha256,
        zeroLeafObservation.SandboxRequestSha256, zeroLeafObservation.GeneratedSourceCount,
        zeroLeafObservation.Evidence, zeroLeafObservation.Execution));
CSharpHlsSnapshotV1 zeroObservedGraphSnapshot = graphWithNodeInputsSnapshot with
{
    GeneratedSources = [],
    ProjectReferences = [zeroObservedLeaf]
};
PinnedRoslynCandidateInputs zeroObservedGraphInputs = new(zeroObservedGraphSnapshot.PrimarySourcePath,
    zeroObservedGraphSnapshot.AssemblyName,
    zeroObservedGraphSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroObservedGraphSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroObservedGraphSnapshot.Defines, "Debug", zeroObservedGraphSnapshot.TargetFramework,
    zeroObservedGraphSnapshot.ProjectSha256, zeroObservedGraphSnapshot.Coverage,
    zeroObservedGraphSnapshot.CompileItemMode, [zeroObservedLeafPinned], [], rootGraphGeneratorInputsDigest);
string zeroObservedGraphDigest = zeroObservedGraphInputs.ComputeInputsDigest(hlsToolchain);
byte[] zeroObservedGraphCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = zeroObservedGraphDigest
});
byte[] zeroObservedGraphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorObservations,
    Snapshot = zeroObservedGraphSnapshot,
    Companion = new(Sha(zeroObservedGraphCompanionBytes), Convert.ToBase64String(zeroObservedGraphCompanionBytes))
});
CSharpHlsRequestResultV2 zeroObservedGraphRead = CSharpHlsRequestReaderV2.Read(
    zeroObservedGraphRequestBytes, Sha(zeroObservedGraphRequestBytes));
Check(zeroObservedGraphRead.Status == "Ready" && zeroObservedGraphRead.SnapshotDigest == zeroObservedGraphDigest &&
      zeroObservedGraphRead.Inputs?.CompileProjectGraph().Nodes.Count == 2,
    $"request v8 must admit a zero-output ProjectReference observation: status={zeroObservedGraphRead.Status}, code={zeroObservedGraphRead.Code}, message={zeroObservedGraphRead.Message}");

using (ECDsa graphAttestationKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    string zeroGraphAttestationKeyId = "fixture-project-graph-issuer-v1";
    CSharpHlsProjectCaptureResultV1 zeroObservedRootCapture = rootGeneratorGraphCapture with
    {
        Snapshot = zeroObservedGraphSnapshot
    };
    RoslynGeneratorSandboxRequest zeroObservedRootRequest =
        CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(zeroObservedRootCapture, generatorHostPins);
    CSharpHlsGeneratedSourceManifestV1 zeroRootManifest = CSharpHlsGeneratedSourceManifestV1.Create(
        zeroObservedGraphDigest, zeroObservedRootRequest, []);
    byte[] zeroRootManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(zeroRootManifest);
    byte[] zeroObservedRootRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(zeroObservedRootRequest);
    RoslynGeneratorExecutionAttestationV1 rootGraphAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        zeroGraphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(), Sha(zeroObservedRootRequestBytes),
        zeroObservedGraphDigest, zeroRootManifestBytes, 0, zeroObservedRootRequest,
        SandboxReceipt(zeroObservedRootRequest), DateTimeOffset.UtcNow);
    RoslynGeneratorExecutionAttestationV1 leafGraphAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        zeroGraphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(), Sha(leafRequestDocument),
        leafInputSnapshotDigest, zeroLeafManifestBytes, 0, leafGeneratorRequest,
        SandboxReceipt(leafGeneratorRequest), DateTimeOffset.UtcNow);
    CSharpHlsProjectNodeSnapshotV1 attestedZeroLeaf = zeroObservedLeaf with
    {
        GeneratorAttestation = leafGraphAttestation
    };
    CSharpHlsSnapshotV1 attestedZeroGraphSnapshot = zeroObservedGraphSnapshot with
    {
        GeneratorAttestation = rootGraphAttestation,
        ProjectReferences = [attestedZeroLeaf]
    };
    byte[] attestedZeroGraphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations,
        Snapshot = attestedZeroGraphSnapshot,
        Companion = new(Sha(zeroObservedGraphCompanionBytes), Convert.ToBase64String(zeroObservedGraphCompanionBytes))
    });
    CSharpHlsRequestResultV2 attestedZeroGraphRead = CSharpHlsRequestReaderV2.Read(
        attestedZeroGraphRequestBytes, Sha(attestedZeroGraphRequestBytes));
    Check(attestedZeroGraphRead.Status == "Ready" &&
          attestedZeroGraphRead.Request?.Snapshot.GeneratorAttestation == rootGraphAttestation &&
          attestedZeroGraphRead.Request.Snapshot.ProjectReferences?.Single().GeneratorAttestation == leafGraphAttestation &&
          CSharpHlsRequestReaderV2.SerializeCanonical(attestedZeroGraphRead.Request).SequenceEqual(attestedZeroGraphRequestBytes),
        $"request v9 canonical round-trip must retain signed attestations for root and every ProjectReference node: status={attestedZeroGraphRead.Status}, code={attestedZeroGraphRead.Code}, message={attestedZeroGraphRead.Message}");
    byte[] missingLeafAttestationBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations,
        Snapshot = attestedZeroGraphSnapshot with
        {
            ProjectReferences = [attestedZeroLeaf with { GeneratorAttestation = null }]
        },
        Companion = new(Sha(zeroObservedGraphCompanionBytes), Convert.ToBase64String(zeroObservedGraphCompanionBytes))
    });
    CSharpHlsRequestResultV2 missingLeafAttestationRead = CSharpHlsRequestReaderV2.Read(
        missingLeafAttestationBytes, Sha(missingLeafAttestationBytes));
    Check(missingLeafAttestationRead.Status == "Refused" && missingLeafAttestationRead.Code == "CWHLS1017",
        "request v9 must refuse when any generator-bearing ProjectReference node lacks its own signed attestation");
}
var semanticFactorySnapshot = graphWithNodeInputsSnapshot with
{
    GeneratorInputs = null,
    GeneratedSources = null,
    GeneratorObservation = null,
    ProjectReferences = []
};
PinnedRoslynCandidateInputs semanticFactoryPinnedInputs = new(semanticFactorySnapshot.PrimarySourcePath,
    semanticFactorySnapshot.AssemblyName,
    semanticFactorySnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    semanticFactorySnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    semanticFactorySnapshot.Defines, "Debug", semanticFactorySnapshot.TargetFramework,
    semanticFactorySnapshot.ProjectSha256, semanticFactorySnapshot.Coverage, semanticFactorySnapshot.CompileItemMode);
string semanticFactorySnapshotDigest = semanticFactoryPinnedInputs.ComputeInputsDigest(hlsToolchain);
byte[] semanticFactoryCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = semanticFactorySnapshotDigest
});
var semanticFactoryCapture = new CSharpHlsProjectCaptureResultV1(CSharpHlsProjectCaptureV1.Schema,
    "CapturedSdkEvaluatedCompileItems", semanticFactorySnapshot.Coverage,
    semanticFactorySnapshot.TargetFramework, "Debug", CSharpHlsRequestReaderV2.BuildSdkVersion,
    semanticFactorySnapshot.ProjectSha256!, semanticFactorySnapshot);
byte[] semanticFactoryCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
var semanticFactoryContext = new CSharpHlsSemanticRequestContextV1(
    CSharpHlsSemanticRequestFactoryV1.ContextSchema, CSharpHlsRequestReaderV2.Profile, "Debug",
    graphRequest.Root, graphRequest.Intent, graphRequest.Target, graphRequest.Toolchain,
    graphRequest.SourceIdentity, Sha(semanticFactoryCompanionBytes), semanticFactoryCompanionBytes);
CSharpHlsSemanticRequestFactoryResultV1 semanticFactoryResult = CSharpHlsSemanticRequestFactoryV1.Create(
    semanticFactoryCaptureBytes, Sha(semanticFactoryCaptureBytes), semanticFactoryContext);
Check(semanticFactoryResult.Status == "Ready" && semanticFactoryResult.RequestBytes is not null &&
      semanticFactoryResult.RequestSha256 == Sha(semanticFactoryResult.RequestBytes) &&
      CSharpHlsRequestReaderV2.Read(semanticFactoryResult.RequestBytes, semanticFactoryResult.RequestSha256).Status == "Ready",
    $"Core semantic request factory must preserve a pinned capture and emit canonical request bytes: {semanticFactoryResult.Code} {semanticFactoryResult.Message}");
CSharpHlsSemanticRequestFactoryResultV1 mismatchedFactoryConfigurationResult = CSharpHlsSemanticRequestFactoryV1.Create(
    semanticFactoryCaptureBytes, Sha(semanticFactoryCaptureBytes), semanticFactoryContext with { Configuration = "Release" });
Check(mismatchedFactoryConfigurationResult.Status == "Refused" && mismatchedFactoryConfigurationResult.Code == "CWHLS1013",
    "Core semantic request factory must refuse a context configuration that differs from the captured project configuration");
string semanticFactoryCapturePath = Path.Combine(projectRoot, "semantic-factory-capture.json");
string semanticFactoryContextPath = Path.Combine(projectRoot, "semantic-factory-context.json");
string semanticFactoryCliOutputPath = Path.Combine(projectRoot, "semantic-factory-request.json");
await File.WriteAllBytesAsync(semanticFactoryCapturePath, semanticFactoryCaptureBytes);
await File.WriteAllBytesAsync(semanticFactoryContextPath, JsonSerializer.SerializeToUtf8Bytes(semanticFactoryContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
TextWriter semanticFactoryConsoleOriginal = Console.Out;
using var semanticFactoryConsole = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int semanticFactoryCliExit;
try
{
    Console.SetOut(semanticFactoryConsole);
    semanticFactoryCliExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
        "--capture", semanticFactoryCapturePath, "--capture-sha256", Sha(semanticFactoryCaptureBytes),
        "--context", semanticFactoryContextPath, "--output", semanticFactoryCliOutputPath]);
}
finally { Console.SetOut(semanticFactoryConsoleOriginal); }
Check(semanticFactoryCliExit == 0 && File.Exists(semanticFactoryCliOutputPath) &&
      Sha(await File.ReadAllBytesAsync(semanticFactoryCliOutputPath)) == semanticFactoryResult.RequestSha256 &&
      semanticFactoryConsole.ToString().Contains(semanticFactoryResult.RequestSha256!, StringComparison.Ordinal),
    "request-from-capture CLI must publish the same canonical bytes and externally report their SHA");
string largeSemanticContextPath = Path.Combine(projectRoot, "semantic-factory-context-large.json");
string largeSemanticOutputPath = Path.Combine(projectRoot, "semantic-factory-request-large.json");
byte[] ordinaryContextBytes = await File.ReadAllBytesAsync(semanticFactoryContextPath);
byte[] largeContextBytes = new byte[ordinaryContextBytes.Length + 70 * 1024];
ordinaryContextBytes.CopyTo(largeContextBytes, 0);
Array.Fill(largeContextBytes, (byte)' ', ordinaryContextBytes.Length, largeContextBytes.Length - ordinaryContextBytes.Length);
await File.WriteAllBytesAsync(largeSemanticContextPath, largeContextBytes);
TextWriter largeSemanticConsoleOriginal = Console.Out;
using var largeSemanticConsole = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int largeSemanticContextExit;
try
{
    Console.SetOut(largeSemanticConsole);
    largeSemanticContextExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
        "--capture", semanticFactoryCapturePath, "--capture-sha256", Sha(semanticFactoryCaptureBytes),
        "--context", largeSemanticContextPath, "--output", largeSemanticOutputPath]);
}
finally { Console.SetOut(largeSemanticConsoleOriginal); }
Check(largeSemanticContextExit == 0 && File.Exists(largeSemanticOutputPath) &&
      Sha(await File.ReadAllBytesAsync(largeSemanticOutputPath)) == semanticFactoryResult.RequestSha256,
    "request-from-capture CLI must accept a typed context larger than 64 KiB and preserve canonical request bytes");
string oversizedSemanticContextPath = Path.Combine(projectRoot, "semantic-factory-context-oversized.json");
await File.WriteAllBytesAsync(oversizedSemanticContextPath,
    new byte[CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes + 1]);
string oversizedSemanticOutputPath = Path.Combine(projectRoot, "semantic-factory-request-oversized.json");
int oversizedSemanticContextExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
    "--capture", semanticFactoryCapturePath, "--capture-sha256", Sha(semanticFactoryCaptureBytes),
    "--context", oversizedSemanticContextPath, "--output", oversizedSemanticOutputPath]);
Check(oversizedSemanticContextExit == 2 && !File.Exists(oversizedSemanticOutputPath),
    "request-from-capture CLI must refuse semantic contexts over 12 MiB before emitting a request");
CSharpHlsSemanticRequestFactoryResultV1 badCapturePinResult = CSharpHlsSemanticRequestFactoryV1.Create(
    semanticFactoryCaptureBytes, new string('0', 64), semanticFactoryContext);
Check(badCapturePinResult.Status == "Refused" && badCapturePinResult.Code == "CWHLS1001",
    "Core semantic request factory must refuse a capture whose external SHA-256 pin does not match");
byte[] missingGeneratorObservationCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryCapture with
    {
        Snapshot = zeroObservedGraphSnapshot with
        {
            ProjectReferences = [zeroObservedLeaf with { GeneratorObservation = null }]
        }
    }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticRequestFactoryResultV1 missingGeneratorObservationResult = CSharpHlsSemanticRequestFactoryV1.Create(
    missingGeneratorObservationCaptureBytes, Sha(missingGeneratorObservationCaptureBytes), semanticFactoryContext);
Check(missingGeneratorObservationResult.Status == "Refused" && missingGeneratorObservationResult.Code == "CWHLS1017",
    $"Core semantic request factory must preserve CWHLS1017 when an analyzer-bearing project node lacks output or zero-output observation: {missingGeneratorObservationResult.Code} {missingGeneratorObservationResult.Message}");
byte[] missingNodeObservationRequest = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorObservations,
    Snapshot = zeroObservedGraphSnapshot with
    {
        ProjectReferences = [zeroObservedLeaf with { GeneratorObservation = null }]
    }
});
Check(CSharpHlsRequestReaderV2.Read(missingNodeObservationRequest, Sha(missingNodeObservationRequest)).Status == "Refused",
    "request v8 must refuse a ProjectReference source generator without output bytes or a zero-output observation");
byte[] staleNodeObservationRequest = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorObservations,
    Snapshot = zeroObservedGraphSnapshot with
    {
        ProjectReferences = [zeroObservedLeaf with
        {
            GeneratorObservation = zeroObservedLeaf.GeneratorObservation! with
            {
                SandboxRequestSha256 = new string('f', 64)
            }
        }]
    }
});
Check(CSharpHlsRequestReaderV2.Read(staleNodeObservationRequest, Sha(staleNodeObservationRequest)).Status == "Refused",
    "request v8 must refuse a ProjectReference zero-output observation whose sandbox request digest changes");

byte[] changedChildAdditionalBytes = "changed child analyzer data"u8.ToArray();
CSharpHlsGeneratorInputCaptureV1 originalChildInputs = graphWithNodeInputsChild.GeneratorInputs!;
CSharpHlsGeneratorInputCaptureV1 changedChildInputs = originalChildInputs with
{
    AdditionalFiles = [originalChildInputs.AdditionalFiles.Single() with
    {
        Sha256 = Sha(changedChildAdditionalBytes),
        Base64 = Convert.ToBase64String(changedChildAdditionalBytes)
    }]
};
byte[] graphWithChangedNodeInputsRequest = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectNodeGeneratorInputs,
    Snapshot = graphWithNodeInputsSnapshot with
    {
        ProjectReferences = [graphWithNodeInputsChild with { GeneratorInputs = changedChildInputs }]
    }
});
CSharpHlsRequestResultV2 changedNodeInputsRead = CSharpHlsRequestReaderV2.Read(
    graphWithChangedNodeInputsRequest, Sha(graphWithChangedNodeInputsRequest));
Check(changedNodeInputsRead.Status == "Refused" && changedNodeInputsRead.SnapshotDigest != graphWithNodeInputsDigest,
    "changing a ProjectReference generator input must invalidate the shared snapshot and companion binding");
byte[] graphNodeInputsUnderV3Bytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    Snapshot = graphWithNodeInputsSnapshot with
    {
        GeneratedSources = null,
        GeneratorInputs = null,
        ProjectReferences = graphWithNodeInputsSnapshot.ProjectReferences!.Select(node => node with
        {
            GeneratedSources = null
        }).ToArray()
    }
});
CSharpHlsRequestResultV2 graphNodeInputsUnderV3Read = CSharpHlsRequestReaderV2.Read(
    graphNodeInputsUnderV3Bytes, Sha(graphNodeInputsUnderV3Bytes));
Check(graphNodeInputsUnderV3Read.Status == "Refused" &&
      graphNodeInputsUnderV3Read.Message.Contains("request schema v7", StringComparison.Ordinal),
    "legacy project graph requests must refuse per-node generator inputs rather than omit them from the digest");
byte[] graphUnderV2Bytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    { SchemaVersion = CSharpHlsRequestReaderV2.Schema });
Check(CSharpHlsRequestReaderV2.Read(graphUnderV2Bytes, Sha(graphUnderV2Bytes)).Code == "CWHLS1016",
    "legacy request v2 must refuse graph payloads and require the versioned v3 contract");
byte[] badGraphReferenceBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    Snapshot = graphSnapshot with
    {
        ProjectReferences = [graphChild with
        {
            Sources = [graphChild.Sources.Single() with { Sha256 = new string('0', 64) }]
        }]
    }
});
Check(CSharpHlsRequestReaderV2.Read(badGraphReferenceBytes, Sha(badGraphReferenceBytes)).Status == "Refused",
    "request v3 must fail closed when a referenced project source byte pin is stale");
byte[] graphGeneratedBytes = "namespace HlsChild.Generated;"u8.ToArray();
string graphGeneratedSha = Sha(graphGeneratedBytes);
CSharpHlsGeneratedSourceV1 graphGeneratedRow = generatedSourceEntries.Single() with
{
    Sha256 = graphGeneratedSha,
    InputSnapshotSha256 = new string('b', 64)
};
var graphGeneratedSnapshot = graphSnapshot with
{
    GeneratedSources = [],
    ProjectReferences = [graphChild with
    {
        Sources = [.. graphChild.Sources, new CSharpHlsSnapshotFileV1(graphGeneratedRow.Path,
            graphGeneratedSha, Convert.ToBase64String(graphGeneratedBytes))],
        GeneratedSources = [graphGeneratedRow]
    }]
};
byte[] graphGeneratedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratedSources,
    Snapshot = graphGeneratedSnapshot
});
Check(CSharpHlsRequestReaderV2.Read(graphGeneratedRequestBytes, Sha(graphGeneratedRequestBytes)) is
        { Status: "Refused" },
    "request v4 must refuse per-project generated-source lineage because only request v7 binds the owning-node observer inputs");
string graphRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-project-graph-" + Guid.NewGuid().ToString("N") + ".json");
string graphWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-project-graph-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(graphWorkspace);
byte[] graphAttestationPublicKey;
string graphAttestationPublicKeyPath = Path.Combine(projectRoot, "project-graph-attestation-public.pem");
string graphAttestationKeyId = "fixture-project-graph-issuer-v1";
byte[] graphRequestAttestedBytes;
using (ECDsa graphAttestationKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    graphAttestationPublicKey = Encoding.UTF8.GetBytes(graphAttestationKey.ExportSubjectPublicKeyInfoPem());
    RoslynGeneratorExecutionAttestationV1 rootGraphAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        graphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(), Sha(combinedRootRequestBytes),
        combinedRootPreGeneratorDigest, combinedRootManifestBytes, combinedRootManifest.Sources.Count,
        combinedRootGeneratorRequest, SandboxReceipt(combinedRootGeneratorRequest), DateTimeOffset.UtcNow);
    RoslynGeneratorExecutionAttestationV1 leafGraphAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        graphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(), Sha(leafRequestDocument),
        leafInputSnapshotDigest, leafManifestBytes, leafManifest.Sources.Count,
        leafGeneratorRequest, SandboxReceipt(leafGeneratorRequest), DateTimeOffset.UtcNow);
    graphRequestAttestedBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations,
        Snapshot = combinedRootAttachedSnapshot with
        {
            SourceRoot = graphWithNodeInputsSnapshot.SourceRoot,
            GeneratorAttestation = rootGraphAttestation,
            ProjectReferences = [attachedLeaf with { GeneratorAttestation = leafGraphAttestation }]
        },
        Companion = new(Sha(attachedGraphCompanionBytes), Convert.ToBase64String(attachedGraphCompanionBytes))
    });
}
await File.WriteAllBytesAsync(graphAttestationPublicKeyPath, graphAttestationPublicKey);
CSharpHlsRequestResultV2 graphAttestedRead = CSharpHlsRequestReaderV2.Read(
    graphRequestAttestedBytes, Sha(graphRequestAttestedBytes));
Check(graphAttestedRead.Status == "Ready",
    "request v9 must admit signed root and ProjectReference observations with nonempty generated-source outputs");
try
{
    await File.WriteAllBytesAsync(graphRequestPath, graphRequestAttestedBytes);
    RoslynGeneratorExecutionAttestationV1 originalLeafAttestation =
        graphAttestedRead.Request!.Snapshot.ProjectReferences!.Single().GeneratorAttestation!;
    byte[] corruptedSignatureBytes = Convert.FromBase64String(originalLeafAttestation.SignatureBase64);
    corruptedSignatureBytes[0] ^= 0x01;
    byte[] invalidGraphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphAttestedRead.Request with
    {
        Snapshot = graphAttestedRead.Request.Snapshot with
        {
            ProjectReferences = [graphAttestedRead.Request.Snapshot.ProjectReferences!.Single() with
            {
                GeneratorAttestation = originalLeafAttestation with
                {
                    SignatureBase64 = Convert.ToBase64String(corruptedSignatureBytes)
                }
            }]
        }
    });
    string invalidGraphRequestPath = Path.Combine(projectRoot, "project-graph-invalid-signature-request.json");
    string invalidGraphWorkspace = Path.Combine(projectRoot, "project-graph-invalid-signature-publication");
    Directory.CreateDirectory(invalidGraphWorkspace);
    await File.WriteAllBytesAsync(invalidGraphRequestPath, invalidGraphRequestBytes);
    TextWriter invalidGraphOutputOriginal = Console.Error;
    using var invalidGraphOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int invalidGraphExit;
    try
    {
        Console.SetError(invalidGraphOutput);
        invalidGraphExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", invalidGraphRequestPath,
            "--request-sha256", Sha(invalidGraphRequestBytes), "--workspace", invalidGraphWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests,
            "--generator-attestation-public-key", graphAttestationPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(graphAttestationPublicKey),
            "--generator-attestation-key-id", graphAttestationKeyId]);
    }
    finally { Console.SetError(invalidGraphOutputOriginal); }
    Check(invalidGraphExit == 2 && invalidGraphOutput.ToString().Contains("CWHLS1017", StringComparison.Ordinal) &&
          !File.Exists(Path.Combine(invalidGraphWorkspace, "studio.project.json")),
        "producer must refuse a corrupted ProjectReference signature before publication");
    TextWriter graphOutputOriginal = Console.Out;
    using var graphOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int graphProducerExit;
    try
    {
        Console.SetOut(graphOutput);
        graphProducerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", graphRequestPath,
            "--request-sha256", Sha(graphRequestAttestedBytes), "--workspace", graphWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests,
            "--generator-attestation-public-key", graphAttestationPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(graphAttestationPublicKey),
            "--generator-attestation-key-id", graphAttestationKeyId]);
    }
    finally { Console.SetOut(graphOutputOriginal); }
    Check(graphProducerExit == 0 && graphOutput.ToString().Contains(attachedGraphDigest, StringComparison.Ordinal),
        "CLI producer must verify signed v9 root and ProjectReference attestations and publish their generated outputs: " + graphOutput);
    JsonElement graphReceipt = JsonDocument.Parse(graphOutput.ToString()).RootElement;
    string graphManifestPath = graphReceipt.GetProperty("publication").GetString()!;
    using JsonDocument graphManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(graphManifestPath));
    JsonElement graphArtifacts = graphManifest.RootElement.GetProperty("artifacts");
    JsonElement graphReceiptGenerated = graphReceipt.GetProperty("receipt").GetProperty("generatedSources");
    string graphGeneratedDisplayPath = "project/" + generatorLeafNode.ProjectId + "/" + leafManifest.Sources.Single().Path;
    string rootGeneratedDisplayPath = combinedRootManifest.Sources.Single().Path;
    JsonElement sourceInventoryArtifact = graphArtifacts.EnumerateArray().Single(artifact =>
        artifact.GetProperty("id").GetString() == "csharp-hls-source-inventory");
    string sourceInventoryPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        sourceInventoryArtifact.GetProperty("relativePath").GetString()!);
    using JsonDocument sourceInventoryDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(sourceInventoryPath));
    Check(graphReceiptGenerated.EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == graphGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == leafManifest.Sources.Single().Sha256) &&
          sourceInventoryDocument.RootElement.GetProperty("generatedSourceFiles").EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == graphGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == leafManifest.Sources.Single().Sha256) &&
          graphReceiptGenerated.EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == rootGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == combinedRootManifest.Sources.Single().Sha256) &&
          sourceInventoryDocument.RootElement.GetProperty("generatedSourceFiles").EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == rootGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == combinedRootManifest.Sources.Single().Sha256),
        "published graph receipt and Studio source inventory must retain root and ProjectReference generator outputs as generated");
    string graphIndexArtifactPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        graphArtifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-design-index")
            .GetProperty("relativePath").GetString()!);
    CSharpHlsDesignIndexV1 graphDesignIndex = CSharpHlsDesignIndexCodecV1.Parse(
        await File.ReadAllBytesAsync(graphIndexArtifactPath));
    string expectedChildCompilerPath = attachedLeafPath;
    CSharpHlsDesignIndexEntryV1 childRootEntry = graphDesignIndex.Roots.Single(root => root.RootId == "hls-child-add");
    Check(childRootEntry is
              { Status: "CandidateHwirPublished", SourcePath: var childRootPath } && childRootPath == expectedChildCompilerPath &&
          childRootEntry.SourceHwirMappings.Any(mapping =>
              mapping.SourcePath == expectedChildCompilerPath && mapping.SourceSymbol == "HlsChild.Helper.Add"),
        $"a companion root owned by a referenced assembly must resolve, lower and retain its exact child source mapping: status={childRootEntry.Status}, code={childRootEntry.Code}, message={childRootEntry.Message}, source={childRootEntry.SourcePath}, mappings={string.Join(";", childRootEntry.SourceHwirMappings.Select(mapping => mapping.SourcePath + "=" + mapping.SourceSymbol))}");
    if (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath))
        Check(childRootEntry.RtlStatus == "CandidateOnly" && childRootEntry.RtlMapping == "Unmapped" &&
              childRootEntry.RtlArtifactId is not null && childRootEntry.RtlArtifactSha256?.Length == 64 &&
              graphArtifacts.EnumerateArray().Any(artifact => artifact.GetProperty("id").GetString() == childRootEntry.RtlArtifactId &&
                  artifact.GetProperty("sha256").GetString() == childRootEntry.RtlArtifactSha256),
            $"pinned firtool child RTL failed: status={childRootEntry.RtlStatus}, mapping={childRootEntry.RtlMapping}, code={childRootEntry.RtlCode}, artifact={childRootEntry.RtlArtifactId}, path={firtoolPath}");
    Check(graphDesignIndex.Roots.Single(root => root.RootId.StartsWith("discovered-intent-", StringComparison.Ordinal) &&
              root.SourcePath == expectedChildCompilerPath) is { Status: "NeedsContract", Code: "CWHLS1201" } &&
          graphDesignIndex.Roots.Any(root => root.RootId == "hls-graph-add" && root.Status == "CandidateHwirPublished"),
        "uncompanioned hardware intent in a referenced assembly must be discovered and reported beside successful graph roots");
    Check(graphDesignIndex.Roots.Single(r => r.RootId == "hls-graph-add").SourceHwirMappings.Any(mapping =>
            mapping.SourcePath == expectedChildCompilerPath && mapping.SourceSymbol == "HlsChild.Helper.Add" &&
            mapping.CanonicalHwirSha256 == graphDesignIndex.Roots.Single(r => r.RootId == "hls-graph-add").CanonicalHwirSha256),
        "published design index must map the exact helper span from its separate project assembly into canonical HWIR");
    string graphInventoryArtifactPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        graphArtifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-source-inventory")
            .GetProperty("relativePath").GetString()!);
    using JsonDocument graphInventory = JsonDocument.Parse(await File.ReadAllBytesAsync(graphInventoryArtifactPath));
    Check(graphInventory.RootElement.GetProperty("symbols").EnumerateArray().Any(symbol =>
            symbol.GetProperty("assembly").GetString() == "HlsChild" &&
            symbol.GetProperty("symbol").GetString() == "global::HlsChild.Helper" &&
            symbol.GetProperty("members").EnumerateArray().Any(member =>
                member.GetProperty("id").GetString()!.Contains("HlsChild.Helper.Add", StringComparison.Ordinal))),
        "source inventory must preserve child project assembly identity and method declarations");
    string graphCapturedArtifactPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        graphArtifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-captured-sources")
            .GetProperty("relativePath").GetString()!);
    using JsonDocument graphCaptured = JsonDocument.Parse(await File.ReadAllBytesAsync(graphCapturedArtifactPath));
    string expectedCapturedChildPath = generatorLeafNode.SourceRoot.TrimEnd('\\', '/') +
        (generatorLeafNode.SourceRoot.Contains('\\') ? "\\" : "/") + "Helper.cs";
    Check(graphCaptured.RootElement.GetProperty("files").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == expectedCapturedChildPath &&
              file.GetProperty("bytes").GetString() == generatorLeafNode.Sources.Single(source => source.Path == "Helper.cs").Base64),
        $"Studio publication must include child project source bytes under their captured source root: expected={expectedCapturedChildPath}; actual={string.Join(";", graphCaptured.RootElement.GetProperty("files").EnumerateArray().Select(file => file.GetProperty("path").GetString()))}");
}
finally
{
    File.Delete(graphRequestPath);
    if (Environment.GetEnvironmentVariable("CW_KEEP_CSHARP_HLS_GRAPH_PUBLICATION") == "1")
        Console.WriteLine("KEPT C# HLS graph publication: " + Path.Combine(graphWorkspace, "studio.project.json"));
    else if (Directory.Exists(graphWorkspace)) Directory.Delete(graphWorkspace, recursive: true);
}
byte[] sdkDefaultCompanionBytes = sdkDefaultCompanion;
var sdkDefaultRequest = positiveRequest with
{
    Snapshot = sdkDefaultCapture.Snapshot with { GeneratorInputs = null },
    Companion = new(Sha(sdkDefaultCompanionBytes), Convert.ToBase64String(sdkDefaultCompanionBytes))
};
byte[] sdkDefaultRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(sdkDefaultRequest);
var sdkDefaultRequestRead = CSharpHlsRequestReaderV2.Read(sdkDefaultRequestBytes, Sha(sdkDefaultRequestBytes));
Check(sdkDefaultRequestRead.Status == "Ready" && sdkDefaultRequestRead.SnapshotDigest == sdkDefaultDigest,
    "versioned producer requests must accept SDK-evaluated source sets and preserve their compiler snapshot digest");
string sdkDefaultRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-default-positive-" + Guid.NewGuid().ToString("N") + ".json");
string sdkDefaultWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-default-publication-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(sdkDefaultWorkspace);
try
{
    await File.WriteAllBytesAsync(sdkDefaultRequestPath, sdkDefaultRequestBytes);
    TextWriter sdkDefaultOutputOriginal = Console.Out;
    using var sdkDefaultOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int sdkDefaultProducerExit;
    try
    {
        Console.SetOut(sdkDefaultOutput);
        sdkDefaultProducerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", sdkDefaultRequestPath,
            "--request-sha256", Sha(sdkDefaultRequestBytes), "--workspace", sdkDefaultWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
    }
    finally { Console.SetOut(sdkDefaultOutputOriginal); }
    Check(sdkDefaultProducerExit == 0 && File.Exists(Path.Combine(sdkDefaultWorkspace, "studio.project.json")),
        "a second SDK-default project capture must complete the shared HLS producer and publish through StudioSnapshotPublisher: " + sdkDefaultOutput);
}
finally
{
    File.Delete(sdkDefaultRequestPath);
    Directory.Delete(sdkDefaultWorkspace, recursive: true);
}
byte[] ambiguousCoverageRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with { CompileItemMode = null }
});
Check(CSharpHlsRequestReaderV2.Read(ambiguousCoverageRequest, Sha(ambiguousCoverageRequest)).Code == "CWHLS1014",
    "producer requests must reject project-evaluated snapshots without an explicit Compile item mode");
byte[] changedCoverageRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with { CompileItemMode = "SdkDefaults" }
});
Check(CSharpHlsRequestReaderV2.Read(changedCoverageRequest, Sha(changedCoverageRequest)).Code == "CWHLS1010",
    "compiler snapshot identity must bind project Compile item coverage mode");
byte[] positiveBytes = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest);
byte[] missingCommitRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    SourceIdentity = positiveRequest.SourceIdentity with { Commit = null! }
});
Check(CSharpHlsRequestReaderV2.Read(missingCommitRequest, Sha(missingCommitRequest)).Code == "CWHLS1007",
    "null commit identity must be refused as a malformed request instead of escaping as a null dereference");
byte[] nullMetadataPathRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with
    {
        MetadataReferences = [positiveRequest.Snapshot.MetadataReferences[0] with { Path = null! },
            .. positiveRequest.Snapshot.MetadataReferences.Skip(1)]
    }
});
Check(CSharpHlsRequestReaderV2.Read(nullMetadataPathRequest, Sha(nullMetadataPathRequest)).Code == "CWHLS1014",
    "null metadata-reference path must be refused by request validation instead of escaping as a null dereference");
byte[] duplicateMetadataPathRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with
    {
        MetadataReferences = [positiveRequest.Snapshot.MetadataReferences[0],
            positiveRequest.Snapshot.MetadataReferences[0] with { Base64 = positiveRequest.Snapshot.MetadataReferences[0].Base64 },
            .. positiveRequest.Snapshot.MetadataReferences.Skip(1)]
    }
});
Check(CSharpHlsRequestReaderV2.Read(duplicateMetadataPathRequest, Sha(duplicateMetadataPathRequest)).Code == "CWHLS1014",
    "snapshot metadata references must not alias the same logical path");
byte[] escapingSourcePathRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with { PrimarySourcePath = "../logic.cs" }
});
Check(CSharpHlsRequestReaderV2.Read(escapingSourcePathRequest, Sha(escapingSourcePathRequest)).Code == "CWHLS1014",
    "snapshot primary source paths must remain canonical relative paths");
if (Environment.GetEnvironmentVariable("CW_KEEP_CSHARP_HLS_REQUEST") is { Length: > 0 } preservedRequestPath)
    await File.WriteAllBytesAsync(Path.GetFullPath(preservedRequestPath), positiveBytes);
string duplicateRequestText = Encoding.UTF8.GetString(positiveBytes).Replace(
    "\"configuration\":\"Debug\"",
    "\"configuration\":\"Debug\",\"configuration\":\"Debug\"", StringComparison.Ordinal);
byte[] duplicateRequest = Encoding.UTF8.GetBytes(duplicateRequestText);
Check(CSharpHlsRequestReaderV2.Read(duplicateRequest, Sha(duplicateRequest)).Status == "Refused",
    "request reader must refuse duplicate JSON properties even with a matching external SHA");
byte[] staleSdkRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Toolchain = positiveRequest.Toolchain with { SdkVersion = "0.0.0-unpinned" }
});
Check(CSharpHlsRequestReaderV2.Read(staleSdkRequest, Sha(staleSdkRequest)).Code == "CWHLS1006",
    "request reader must refuse an SDK version that differs from the producer build SDK");
byte[] mismatchedConfigurationRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with
    {
        Defines = positiveRequest.Snapshot.Defines.Where(value => value != "DEBUG").ToArray()
    }
});
Check(CSharpHlsRequestReaderV2.Read(mismatchedConfigurationRequest, Sha(mismatchedConfigurationRequest)).Code == "CWHLS1013",
    "request reader must refuse Debug configuration when the captured SDK symbols do not contain DEBUG");
byte[] unsupportedTfmRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with { TargetFramework = "net9.0" }
});
Check(CSharpHlsRequestReaderV2.Read(unsupportedTfmRequest, Sha(unsupportedTfmRequest)).Code == "CWHLS1014",
    "request reader must refuse a target framework that is outside the pinned reference-pack profile");
byte[] unqualifiedFirtoolRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    Toolchain = positiveRequest.Toolchain with
    {
        CirctExecutablePath = "/opt/circuitweave/bin/firtool",
        CirctExecutableSha256 = new string('0', 64)
    }
});
Check(CSharpHlsRequestReaderV2.Read(unqualifiedFirtoolRequest, Sha(unqualifiedFirtoolRequest)).Code == "CWHLS1015",
    "request reader must refuse a firtool executable that does not match the qualified binary digest");
try
{
    await File.WriteAllBytesAsync(positiveRequestPath, positiveBytes);
string missingIdentityWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-missing-producer-identity-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(missingIdentityWorkspace);
TextWriter missingIdentityErrorOriginal = Console.Error;
using var missingIdentityError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int missingIdentityExit;
try
{
    Console.SetError(missingIdentityError);
    missingIdentityExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", positiveRequestPath,
        "--request-sha256", Sha(positiveBytes), "--workspace", missingIdentityWorkspace]);
}
finally { Console.SetError(missingIdentityErrorOriginal); }
Check(missingIdentityExit == 2 && missingIdentityError.ToString().Contains("producer image and source snapshot SHA-256 pins are required", StringComparison.Ordinal) &&
      !File.Exists(Path.Combine(missingIdentityWorkspace, "studio.project.json")),
    "producer must refuse publication when receipt image/source identities are not pinned");
Directory.Delete(missingIdentityWorkspace, true);
    TextWriter originalOutput = Console.Out;
    using var positiveOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int positiveExit;
    try
    {
        Console.SetOut(positiveOutput);
        positiveExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", positiveRequestPath,
            "--request-sha256", Sha(positiveBytes), "--workspace", publicationWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
    }
    finally { Console.SetOut(originalOutput); }
    Check(positiveExit == 0 && File.Exists(Path.Combine(publicationWorkspace, "studio.project.json")),
        "valid explicit C# request must produce a Studio publication");
    string acceptedPointerPath = Path.Combine(publicationWorkspace, "studio.project.json");
    byte[] acceptedPointerBytes = await File.ReadAllBytesAsync(acceptedPointerPath);
    byte[] badPinnedRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
    {
        Toolchain = positiveRequest.Toolchain with
        {
            CirctExecutablePath = "/opt/circuitweave/bin/firtool",
            CirctExecutableSha256 = new string('0', 64)
        }
    });
    await File.WriteAllBytesAsync(positiveRequestPath, badPinnedRequest);
    TextWriter invalidPinOutputOriginal = Console.Out;
    using var invalidPinOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int invalidPinExit;
    try
    {
        Console.SetOut(invalidPinOutput);
        invalidPinExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", positiveRequestPath,
            "--request-sha256", Sha(badPinnedRequest), "--workspace", publicationWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
    }
    finally { Console.SetOut(invalidPinOutputOriginal); }
    using JsonDocument invalidPinResult = JsonDocument.Parse(invalidPinOutput.ToString());
    Check(invalidPinExit == 2 && invalidPinResult.RootElement.GetProperty("code").GetString() == "CWHLS1015" &&
          (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(acceptedPointerBytes),
        "a refused toolchain pin must leave the previously accepted Studio pointer byte-for-byte intact");
    await File.WriteAllBytesAsync(positiveRequestPath, positiveBytes);
    using JsonDocument producerOutput = JsonDocument.Parse(positiveOutput.ToString());
    JsonElement receiptView = producerOutput.RootElement.GetProperty("receipt");
    Check(receiptView.GetProperty("schema").GetString() == "circuitweave.csharp-hls-receipt/v1" &&
          receiptView.GetProperty("requestSha256").GetString() == Sha(positiveBytes) &&
          receiptView.GetProperty("producerImageSha256").GetString() == producerImageShaForTests &&
          receiptView.GetProperty("producerSourceSnapshotSha256").GetString() == producerSourceSnapshotShaForTests &&
          receiptView.GetProperty("manifestSha256").GetString() == Sha(await File.ReadAllBytesAsync(acceptedPointerPath)) &&
          receiptView.GetProperty("studioSnapshotSha256").GetString() == producerOutput.RootElement.GetProperty("studioSnapshot").GetString() &&
          receiptView.GetProperty("profileId").GetString() == CSharpHlsRequestReaderV2.Profile &&
          receiptView.GetProperty("configuration").GetString() == positiveRequest.Configuration &&
          receiptView.GetProperty("targetFramework").GetString() == positiveRequest.Snapshot.TargetFramework &&
          receiptView.GetProperty("producerVersion").GetString() == typeof(CircuitWeave.Cli.Program).Assembly.GetName().Version!.ToString() &&
          receiptView.GetProperty("toolchain").GetProperty("sdkVersion").GetString() == positiveRequest.Toolchain.SdkVersion &&
          receiptView.GetProperty("toolchain").GetProperty("languageVersion").GetString() == positiveRequest.Toolchain.LanguageVersion &&
          receiptView.GetProperty("toolchain").GetProperty("roslynVersion").GetString() == positiveRequest.Toolchain.RoslynVersion &&
          receiptView.GetProperty("toolchain").GetProperty("backendId").GetString() == positiveRequest.Toolchain.BackendId &&
          receiptView.GetProperty("toolchain").GetProperty("firtoolVersion").GetString() ==
              (string.IsNullOrWhiteSpace(firtoolPath) ? null : "1.160.0") &&
          receiptView.GetProperty("toolchain").GetProperty("firtoolSha256").GetString() ==
              (string.IsNullOrWhiteSpace(firtoolPath) ? null : CirctScalarCandidateEmitter.QualifiedExecutableSha256) &&
          receiptView.GetProperty("generatedSources").GetArrayLength() == 0 &&
          receiptView.GetProperty("sourceIdentity").GetProperty("repository").GetString() == positiveRequest.SourceIdentity.Repository &&
          receiptView.GetProperty("sourceIdentity").GetProperty("commit").GetString() == positiveRequest.SourceIdentity.Commit &&
          receiptView.GetProperty("root").GetProperty("selector").GetString()!.Length <= 8192 &&
          receiptView.GetProperty("rootResolution").EnumerateArray().All(r => r.GetProperty("message").GetString()!.Length <= 512) &&
          receiptView.GetProperty("root").GetProperty("sourceSha256").GetString() == Sha(positiveSource) &&
          receiptView.GetProperty("hwir").GetProperty("previewSha256").GetString()?.Length == 64 &&
          receiptView.GetProperty("sourceMap").GetProperty("previewSha256").GetString()?.Length == 64 &&
          receiptView.GetProperty("rtl").GetProperty("mapping").GetString() == "Unmapped" &&
          receiptView.GetProperty("rtl").GetProperty("status").GetString() ==
              (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath) ? "CandidateOnly" : "NotRun") &&
          receiptView.GetProperty("manifestSha256").GetString()?.Length == 64 &&
          receiptView.GetProperty("rootResolution").GetArrayLength() == 9 &&
          receiptView.GetProperty("rootResolution").EnumerateArray().Any(r => r.GetProperty("rootId").GetString() == "hls-smoke-add" &&
              r.GetProperty("symbolStatus").GetString() == "Resolved" && r.GetProperty("selected").GetBoolean()) &&
          receiptView.GetProperty("rootResolution").EnumerateArray().Any(r => r.GetProperty("rootId").GetString() == "hls-unmatched-root" &&
              r.GetProperty("symbolStatus").GetString() == "Refused" && r.GetProperty("code").GetString() == "CWHLS1103") &&
          receiptView.GetProperty("rootResolution").EnumerateArray().Any(r => r.GetProperty("symbolStatus").GetString() == "NeedsContract" &&
              r.GetProperty("code").GetString() == "CWHLS1201" && r.GetProperty("message").GetString()!.Contains("HwRegister", StringComparison.Ordinal)) &&
          receiptView.GetProperty("rootResolution").EnumerateArray().Any(r => r.GetProperty("rootId").GetString() == "hls-smoke-future" &&
              r.GetProperty("symbolStatus").GetString() == "NeedsContract" && r.GetProperty("code").GetString() == "CWHLS1202" &&
              r.GetProperty("message").GetString()!.Contains("HwWidthAttribute", StringComparison.Ordinal)) &&
          receiptView.GetProperty("rootResolution").EnumerateArray().Any(r => r.GetProperty("rootId").GetString() == "hls-smoke-tick" &&
              r.GetProperty("symbolStatus").GetString() == "NeedsContract" && r.GetProperty("code").GetString() == "CWHLS1202" &&
              r.GetProperty("sourcePath").GetString() == "logic.cs" && r.GetProperty("start").GetInt32() == tickAttributeStart &&
              r.GetProperty("length").GetInt32() == tickAttributeLength),
        "receipt must report all companion outcomes and discovered hardware-intent methods that lack an exact profile contract: " +
            receiptView.GetProperty("rtl").GetRawText() + " roots=" + receiptView.GetProperty("rootResolution").GetRawText() +
            $" checks=[rootCount:{receiptView.GetProperty("rootResolution").GetArrayLength()},tick:{receiptView.GetProperty("rootResolution").EnumerateArray().Single(r => r.GetProperty("rootId").GetString() == "hls-smoke-tick").GetProperty("start").GetInt32()}/{tickAttributeStart}+{receiptView.GetProperty("rootResolution").EnumerateArray().Single(r => r.GetProperty("rootId").GetString() == "hls-smoke-tick").GetProperty("length").GetInt32()}/{tickAttributeLength},rtlStatus:{receiptView.GetProperty("rtl").GetProperty("status").GetString()},hwir:{receiptView.GetProperty("hwir").GetRawText()},sourceMap:{receiptView.GetProperty("sourceMap").GetRawText()},toolchain:{receiptView.GetProperty("toolchain").GetRawText()}]");
    JsonElement receiptDesignIndex = receiptView.GetProperty("designIndex");
    Check(receiptDesignIndex.GetProperty("schema").GetString() == CSharpHlsDesignIndexCodecV1.Schema &&
          receiptDesignIndex.GetProperty("defaultRootId").GetString() == "hls-smoke-add" &&
          receiptDesignIndex.GetProperty("roots").GetArrayLength() == 9 &&
          receiptDesignIndex.GetProperty("roots").EnumerateArray().Single(r =>
              r.GetProperty("rootId").GetString() == "hls-smoke-add").GetProperty("sourceHwirMappingStatus").GetString() == "Partial" &&
          receiptDesignIndex.GetProperty("roots").EnumerateArray().Single(r =>
              r.GetProperty("rootId").GetString() == "hls-smoke-divide").GetProperty("diagnosticCount").GetInt32() == 1,
        "bounded host receipt must include root outcomes and the versioned manifest index identity");
    using JsonDocument published = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace, "studio.project.json")));
    JsonElement artifacts = published.RootElement.GetProperty("artifacts");
    string ArtifactPath(string id) => Path.Combine(publicationWorkspace,
        artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == id).GetProperty("relativePath").GetString()!);
    Check(artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == "csharp-hls-source-inventory") &&
          artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == "csharp-hls-captured-sources"),
        "publication must include the source inventory and its pinned captured bytes");
    JsonElement indexArtifact = artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-design-index");
    byte[] designIndexBytes = await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        indexArtifact.GetProperty("relativePath").GetString()!));
    CSharpHlsDesignIndexV1 designIndex = CSharpHlsDesignIndexCodecV1.Parse(designIndexBytes);
    JsonElement rtlLocationMapArtifact = artifacts.EnumerateArray().Single(a =>
        a.GetProperty("id").GetString() == CSharpHlsRtlLocationMapCodecV1.ArtifactId);
    byte[] rtlLocationMapBytes = await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        rtlLocationMapArtifact.GetProperty("relativePath").GetString()!));
    CSharpHlsRtlLocationMapV1 rtlLocationMap = CSharpHlsRtlLocationMapCodecV1.Read(rtlLocationMapBytes);
    Check(Sha(rtlLocationMapBytes) == rtlLocationMapArtifact.GetProperty("sha256").GetString() &&
          rtlLocationMapBytes.Length == rtlLocationMapArtifact.GetProperty("byteLength").GetInt32() &&
          rtlLocationMap.Schema == CSharpHlsRtlLocationMapCodecV1.Schema &&
          rtlLocationMap.SnapshotSha256 == designIndex.SnapshotSha256 &&
          rtlLocationMap.CompanionSha256 == designIndex.CompanionSha256 &&
          rtlLocationMap.Roots.Count == designIndex.Roots.Count &&
          rtlLocationMap.Roots.Select(row => row.RootId).SequenceEqual(
              rtlLocationMap.Roots.Select(row => row.RootId).OrderBy(id => id, StringComparer.Ordinal)) &&
          designIndex.Roots.All(root => root.RtlMapping ==
              rtlLocationMap.Roots.Single(row => row.RootId == root.RootId).Status),
        "publication must bind its canonical RTL location map to the snapshot, companions and every design-index root");
    bool rejectedDuplicateLocationRoot = false;
    try
    {
        _ = CSharpHlsRtlLocationMapCodecV1.Serialize(rtlLocationMap with
        { Roots = rtlLocationMap.Roots.Concat([rtlLocationMap.Roots[0]]).ToArray() });
    }
    catch (InvalidDataException) { rejectedDuplicateLocationRoot = true; }
    Check(rejectedDuplicateLocationRoot,
        "RTL location map must refuse duplicate root identities instead of making the source/RTL mapping ambiguous");
    bool nativeFirtoolEnabled = OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath);
    Check(nativeFirtoolEnabled
            ? rtlLocationMap.Roots.Single(row => row.RootId == "hls-smoke-add").Status == "ExactLocationCandidate"
            : rtlLocationMap.Roots.Single(row => row.RootId == "hls-smoke-add") is
                { Status: "Unmapped", Reason.Length: > 0 },
        "default-root location must be exact only with pinned RTL emission and otherwise carry an explicit unmapped reason");
    Check(designIndex.DefaultRootId == "hls-smoke-add" && designIndex.SnapshotSha256 == hlsSnapshotDigest &&
          designIndex.CompanionSha256 == Sha(multiRootCompanionSource) && designIndex.Roots.Count == 9 &&
          designIndex.Roots.Count(r => r.Status == "CandidateHwirPublished") == 3 &&
          designIndex.Roots.Single(r => r.RootId == "hls-unmatched-root").Status == "Refused" &&
          designIndex.Roots.Single(r => r.RootId == "hls-smoke-divide") is { Status: "NeedsContract" } refusedDivide &&
          refusedDivide.Diagnostics.Any(d => d.SourcePath == "logic.cs" && d.Start == divideOperationStart && d.Length == 5) &&
          designIndex.Roots.Single(r => r.RootId == "hls-smoke-not-equal") is { Status: "CandidateHwirPublished", Code: "CWHLS0000" } admittedNotEqual &&
          admittedNotEqual.SourcePath == "logic.cs" && admittedNotEqual.SourceSha256 == Sha(positiveSource) &&
          admittedNotEqual.Diagnostics.All(d => d.Start != notEqualOperationStart) &&
          designIndex.Roots.Single(r => r.RootId == "hls-smoke-future") is { Status: "NeedsContract", Code: "CWHLS1202" } conflictingParameterWidth &&
          conflictingParameterWidth.Diagnostics.Any(d => d.Message.Contains("HwWidthAttribute", StringComparison.Ordinal)) &&
          designIndex.Roots.Single(r => r.Code == "CWHLS1203" && r.Diagnostics.Any(d => d.Start == futureTypeIntentStart)) is
              { Status: "NeedsContract", SourcePath: "logic.cs", Code: "CWHLS1203" } discoveredType &&
          discoveredType.Diagnostics.Any(d => d.Message.Contains("HwIgnore", StringComparison.Ordinal) && d.Message.Contains("reason", StringComparison.OrdinalIgnoreCase)) &&
          discoveredType.Diagnostics.Any(d => d.Start == futureTypeIntentStart && d.Length == futureTypeIntentLength) &&
          designIndex.Roots.Single(r => r.Code == "CWHLS1201" && r.Diagnostics.Any(d => d.Start == stateIntentStart)) is
              { Status: "NeedsContract", SourcePath: "logic.cs" } discoveredState &&
          discoveredState.Diagnostics.Any(d => d.Message.Contains("HwRegister", StringComparison.Ordinal) &&
              d.Start == stateIntentStart && d.Length == stateIntentLength) &&
          designIndex.Roots.Single(r => r.RootId == "hls-smoke-tick") is { Status: "NeedsContract", Code: "CWHLS1202" } conflictingClocked &&
          conflictingClocked.Diagnostics.Any(d => d.Message.Contains("HwClockedAttribute", StringComparison.Ordinal) &&
              d.SourcePath == "logic.cs" && d.Start == tickAttributeStart && d.Length == tickAttributeLength) &&
          designIndex.Roots.Where(r => r.Status == "CandidateHwirPublished").All(r =>
              artifacts.EnumerateArray().Any(a =>
              a.GetProperty("id").GetString() == r.DesignArtifactId && a.GetProperty("kind").GetString() == "hardwareIr" &&
              a.GetProperty("sha256").GetString() == r.DesignArtifactSha256)),
        "one publication must index each independent root to a SHA-pinned canonical HWIR artifact and preserve refused roots");
    CSharpHlsDesignIndexEntryV1[] rtlRootEntries = designIndex.Roots
        .Where(r => r.Status == "CandidateHwirPublished").ToArray();
    Check(nativeFirtoolEnabled
            ? rtlRootEntries.Count(r => r.RtlStatus == "CandidateOnly") == 3 &&
              rtlRootEntries.All(r => r.RtlStatus == "CandidateOnly" && r.RtlArtifactId is not null &&
                  artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == r.RtlArtifactId &&
                      a.GetProperty("kind").GetString() == "systemVerilog" &&
                      a.GetProperty("sha256").GetString() == r.RtlArtifactSha256))
            : rtlRootEntries.All(r => r.RtlStatus == "NotRun" && r.RtlArtifactId is null),
        "each independent scalar root must have its own firtool candidate artifact and design-index SHA, or an explicit NotRun status");
    CSharpHlsDesignIndexEntryV1 addDesignIndex = designIndex.Roots.Single(r => r.RootId == "hls-smoke-add");
    string helperTextForMapping = Encoding.UTF8.GetString(helperSource);
    CSharpHlsSourceHwirMappingV1 helperMapping = addDesignIndex.SourceHwirMappings.Single(m =>
        m.SourcePath == "helper.cs" && m.SourceSymbol == "HlsSmoke.Helper.Add");
    Check(helperMapping.SourceSha256 == Sha(helperSource) &&
          helperMapping.SourceSpanSha256 == Sha(Encoding.UTF8.GetBytes(helperTextForMapping.Substring(
              helperMapping.SourceSpanStart, helperMapping.SourceSpanLength))) &&
          helperMapping.SourceRole == "DependencyBody" && helperMapping.HwirElementKind == "node" &&
          helperMapping.HwirElementId.StartsWith("hls_add:", StringComparison.Ordinal) &&
          helperMapping.CanonicalHwirSha256 == addDesignIndex.CanonicalHwirSha256 &&
          helperMapping.CanonicalHwirSha256 != addDesignIndex.ValidatorDigest,
        "source-to-HWIR index must bind the exact helper span SHA to a canonical node and leave RTL mapping separate");
    bool rejectedBadSourceHwirMapping = false;
    try
    {
        _ = CSharpHlsDesignIndexCodecV1.Serialize(designIndex with
        {
            Roots = designIndex.Roots.Select(root => root.RootId == "hls-smoke-add" ? root with
            {
                SourceHwirMappings = root.SourceHwirMappings.Select(mapping => mapping.SourcePath == "helper.cs"
                    ? mapping with { CanonicalHwirSha256 = root.ValidatorDigest! } : mapping).ToArray()
            } : root).ToArray()
        });
    }
    catch (InvalidDataException) { rejectedBadSourceHwirMapping = true; }
    Check(rejectedBadSourceHwirMapping, "source-to-HWIR index must reject a validator digest substituted for canonical HWIR SHA");
    JsonElement sourceInventoryArtifact = artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-source-inventory");
    using JsonDocument sourceInventory = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        sourceInventoryArtifact.GetProperty("relativePath").GetString()!)));
    Check(sourceInventory.RootElement.GetProperty("captureVerification").GetProperty("rootProject").GetString() == "matched",
        "the Studio source inventory reader contract requires matched root project capture when project SHA is pinned");
    JsonElement sourceTypes = sourceInventory.RootElement.GetProperty("symbols");
    JsonElement capturedFileIdentities = sourceInventory.RootElement.GetProperty("capturedSourceFiles");
    Check(capturedFileIdentities.GetArrayLength() == 3 &&
          capturedFileIdentities.EnumerateArray().All(file => file.GetProperty("path").GetString()!.StartsWith(
              @"C:\cw-hls\fixture\", StringComparison.Ordinal)) &&
          capturedFileIdentities.EnumerateArray().Select(file => file.GetProperty("relativePath").GetString())
              .OrderBy(path => path, StringComparer.Ordinal)
              .SequenceEqual(new[] { "helper.cs", "logic.cs", "other.cs" }) &&
          sourceTypes.GetArrayLength() == 5 &&
          sourceTypes.EnumerateArray().Any(type => type.GetProperty("symbol").GetString() == "global::HlsSmoke.Logic" &&
              type.GetProperty("declarations").GetArrayLength() == 1) &&
          sourceTypes.EnumerateArray().All(type => type.GetProperty("coverage").GetProperty("inventory").GetString() == "partial-semantic") &&
          sourceTypes.EnumerateArray().Any(type => type.GetProperty("members").EnumerateArray().Any(member =>
              member.GetProperty("id").GetString()!.StartsWith("M:HlsSmoke.Logic.Add(", StringComparison.Ordinal))),
        "publication must retain every captured file and expose bounded method identities for source navigation");
    JsonElement receiptSourceClassification = receiptView.GetProperty("sourceClassification");
    Check(receiptSourceClassification.GetProperty("schema").GetString() == CSharpHlsSourceClassificationCodecV1.Schema &&
          receiptSourceClassification.GetProperty("fileCount").GetInt32() == 3 &&
          artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == "csharp-hls-source-classification" &&
              a.GetProperty("sha256").GetString() == receiptSourceClassification.GetProperty("sha256").GetString()),
        "receipt must bind a source-classification artifact covering every explicit compile input");
    CSharpHlsSourceClassificationV1 sourceClassification = CSharpHlsSourceClassificationCodecV1.Parse(
        await File.ReadAllBytesAsync(ArtifactPath("csharp-hls-source-classification")));
    Check(sourceClassification.SnapshotSha256 == hlsSnapshotDigest &&
          sourceClassification.CompanionSha256 == Sha(multiRootCompanionSource) &&
          sourceClassification.Files.Count == 3 &&
          sourceClassification.Files.Single(f => f.Path == "logic.cs") is
              { Disposition: "HardwareRootSource" } rootSource && rootSource.RootIds.Count == 9 &&
          rootSource.RootIds.Contains("hls-smoke-future") &&
              rootSource.RootIds.Contains("hls-smoke-add") && rootSource.RootIds.Contains("hls-unmatched-root") &&
          sourceClassification.Files.Single(f => f.Path == "helper.cs") is
              { Disposition: "DependencyOnly" } helperFile && helperFile.RootIds.Contains("hls-smoke-add") &&
          sourceClassification.Files.Single(f => f.Path == "other.cs") is
              { Disposition: "UnreferencedSource", RootIds.Count: 0 },
        "source classification must report root, helper dependency and unreferenced captured source files");
    using JsonDocument sourceMap = JsonDocument.Parse(await File.ReadAllBytesAsync(ArtifactPath("source-map")));
    JsonElement mappings = sourceMap.RootElement.GetProperty("mappings");
    Check(sourceMap.RootElement.GetProperty("completeness").GetString() == "partial" && mappings.GetArrayLength() > 0 &&
          mappings.EnumerateArray().Where(m => m.GetProperty("graphNodeId").GetString()!.StartsWith("hwir:", StringComparison.Ordinal))
              .All(m => m.GetProperty("hwirNodeId").GetString() is { Length: > 0 }) &&
          mappings.EnumerateArray().Any(m => m.GetProperty("source").GetProperty("relativePath").GetString() == "helper.cs") &&
          mappings.EnumerateArray().All(m => !m.TryGetProperty("rtlSignal", out JsonElement rtl) || rtl.ValueKind == JsonValueKind.Null),
        "Studio source map must carry compiler HWIR origins and leave RTL unmapped");
}
finally
{
    File.Delete(positiveRequestPath);
    if (Environment.GetEnvironmentVariable("CW_KEEP_CSHARP_HLS_PUBLICATION") == "1")
        Console.WriteLine("KEPT C# HLS publication: " + Path.Combine(publicationWorkspace, "studio.project.json"));
    else Directory.Delete(publicationWorkspace, true);
}
string zeroObservationRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-zero-observation-" + Guid.NewGuid().ToString("N") + ".json");
string zeroObservationWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-zero-observation-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(zeroObservationWorkspace);
string receiptCaptureSha256 = new string('c', 64);
CSharpHlsRequestResultV2 zeroObservationRequestRead = CSharpHlsRequestReaderV2.Read(
    zeroOutputRequest, Sha(zeroOutputRequest));
Check(zeroObservationRequestRead.Status == "Ready" && zeroObservationRequestRead.Request is not null,
    "zero-output request fixture must be valid before adding capture identity");
byte[] producerIdentityRequest = CSharpHlsRequestReaderV2.SerializeCanonical(zeroObservationRequestRead.Request! with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity,
    CaptureSha256 = receiptCaptureSha256
});
Check(CSharpHlsRequestReaderV2.Read(producerIdentityRequest, Sha(producerIdentityRequest)).Status == "Ready",
    "request v10 must retain generator lineage while pinning the originating capture digest");
try
{
    await File.WriteAllBytesAsync(zeroObservationRequestPath, producerIdentityRequest);
    TextWriter zeroOutputOriginal = Console.Out;
    using var zeroOutputText = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int zeroOutputExit;
    try
    {
        Console.SetOut(zeroOutputText);
        zeroOutputExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request",
            zeroObservationRequestPath, "--request-sha256", Sha(producerIdentityRequest), "--workspace", zeroObservationWorkspace,
            "--producer-image-sha256", new string('a', 64),
            "--producer-source-snapshot-sha256", new string('b', 64)]);
    }
    finally { Console.SetOut(zeroOutputOriginal); }
    JsonElement zeroOutputReceipt = JsonDocument.Parse(zeroOutputText.ToString()).RootElement
        .GetProperty("receipt");
    Check(zeroOutputExit == 0 && zeroOutputReceipt.GetProperty("generatorObservations").GetArrayLength() == 1 &&
          zeroOutputReceipt.GetProperty("generatorObservations")[0].GetProperty("generatedSourceCount").GetInt32() == 0 &&
          zeroOutputReceipt.GetProperty("generatorObservations")[0].GetProperty("sandboxRequestSha256").GetString() ==
              sandboxRequest.RequestDigest &&
          zeroOutputReceipt.GetProperty("producerImageSha256").GetString() == new string('a', 64) &&
          zeroOutputReceipt.GetProperty("producerSourceSnapshotSha256").GetString() == new string('b', 64) &&
          zeroOutputReceipt.GetProperty("captureSha256").GetString() == receiptCaptureSha256,
        "producer receipt must preserve generator lineage and bind capture, producer image and source snapshot identities");
    TextWriter invalidIdentityErrorOriginal = Console.Error;
    using var invalidIdentityError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int invalidIdentityExit;
    try
    {
        Console.SetError(invalidIdentityError);
        invalidIdentityExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request",
            zeroObservationRequestPath, "--request-sha256", Sha(producerIdentityRequest), "--workspace", zeroObservationWorkspace,
            "--producer-image-sha256", "bad", "--producer-source-snapshot-sha256", new string('b', 64)]);
    }
    finally { Console.SetError(invalidIdentityErrorOriginal); }
    Check(invalidIdentityExit == 2 && invalidIdentityError.ToString().Contains("CWHLS2003", StringComparison.Ordinal),
        "producer must fail closed when either supplied producer identity digest is malformed");

    string linkedWorkspaceTarget = Path.Combine(Path.GetTempPath(), "cw-hls-linked-workspace-target-" + Guid.NewGuid().ToString("N"));
    string linkedWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-linked-workspace-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(linkedWorkspaceTarget);
    try
    {
        if (!TryCreateLinkedDirectory(linkedWorkspace, linkedWorkspaceTarget))
            throw new IOException("Unable to create a directory symlink or junction.");
        TextWriter linkedWorkspaceErrorOriginal = Console.Error;
        using var linkedWorkspaceError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        int linkedWorkspaceExit;
        try
        {
            Console.SetError(linkedWorkspaceError);
            linkedWorkspaceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request",
                zeroObservationRequestPath, "--request-sha256", Sha(producerIdentityRequest), "--workspace", linkedWorkspace,
                "--producer-image-sha256", new string('a', 64),
                "--producer-source-snapshot-sha256", new string('b', 64)]);
        }
        finally { Console.SetError(linkedWorkspaceErrorOriginal); }
        Check(linkedWorkspaceExit == 2 && linkedWorkspaceError.ToString().Contains("CWHLS2003", StringComparison.Ordinal) &&
              !File.Exists(Path.Combine(linkedWorkspaceTarget, "studio.project.json")) &&
              !Directory.EnumerateFileSystemEntries(linkedWorkspaceTarget).Any(),
            "producer must refuse linked workspace roots before publishing through the link");
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
    {
        Console.WriteLine("NOTRUN linked producer workspace refusal: directory link creation unavailable (" + ex.GetType().Name + ").");
    }
    finally
    {
        if (Directory.Exists(linkedWorkspace)) Directory.Delete(linkedWorkspace);
        Directory.Delete(linkedWorkspaceTarget, true);
    }
}
finally
{
    File.Delete(zeroObservationRequestPath);
    Directory.Delete(zeroObservationWorkspace, true);
}
byte[] unsupportedHelper = Encoding.UTF8.GetBytes("namespace HlsSmoke { internal static class Helper { internal static uint Add(uint a, uint b) => a / b; } }");
var unsupportedInputs = new PinnedRoslynCandidateInputs("logic.cs", "HlsSmoke",
    [("logic.cs", positiveSource, Sha(positiveSource)), ("helper.cs", unsupportedHelper, Sha(unsupportedHelper))],
    metadataRows, projectCapture.Snapshot.Defines, projectCapture.Configuration,
    projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
string unsupportedDigest = unsupportedInputs.ComputeInputsDigest(hlsToolchain);
byte[] unsupportedCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet with { SnapshotSha256 = unsupportedDigest });
var unsupportedResolution = CSharpHlsCompanionResolverV1.Resolve(unsupportedCompanion, unsupportedDigest,
    positiveRequest.SourceIdentity.Repository, positiveRequest.SourceIdentity.Commit, unsupportedInputs, hlsToolchain);
var unsupportedBinding = unsupportedResolution.Bindings.Single(b => b.BindingId == "hls-smoke-add");
var unsupportedFrontend = new BoundedRoslynHardwareFrontend(unsupportedInputs).Extract(
    unsupportedInputs.CreateRequest(hlsToolchain, "HlsSmoke.Logic.Add(System.UInt32,System.UInt32):System.UInt32"), unsupportedBinding);
Check(unsupportedFrontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      unsupportedFrontend.CandidateDesign is null && unsupportedFrontend.OwnedBodySourcePaths?.Contains("helper.cs") == true,
    "a failed lowering must retain the exact source-owned closure discovered before the refusal");
var unsupportedRequest = positiveRequest with
{
    Snapshot = positiveRequest.Snapshot with
    {
        PrimarySourcePath = "logic.cs",
        Sources = [new("logic.cs", Sha(positiveSource), Convert.ToBase64String(positiveSource)),
            new("helper.cs", Sha(unsupportedHelper), Convert.ToBase64String(unsupportedHelper))]
    },
    Companion = new(Sha(unsupportedCompanion), Convert.ToBase64String(unsupportedCompanion))
};
string unsupportedRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-unsupported-" + Guid.NewGuid().ToString("N") + ".json");
string unsupportedWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-unsupported-workspace-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(unsupportedWorkspace);
try
{
    byte[] unsupportedBytes = CSharpHlsRequestReaderV2.SerializeCanonical(unsupportedRequest);
    await File.WriteAllBytesAsync(unsupportedRequestPath, unsupportedBytes);
    TextWriter originalOutput = Console.Out;
    using var unsupportedOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int unsupportedExit;
    try
    {
        Console.SetOut(unsupportedOutput);
        unsupportedExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", unsupportedRequestPath,
            "--request-sha256", Sha(unsupportedBytes), "--workspace", unsupportedWorkspace,
            "--producer-image-sha256", producerImageShaForTests,
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
    }
    finally { Console.SetOut(originalOutput); }
    using JsonDocument unsupportedResult = JsonDocument.Parse(unsupportedOutput.ToString());
    JsonElement diagnostic = unsupportedResult.RootElement.GetProperty("diagnostics")[0];
    Check(unsupportedExit == 2 && unsupportedResult.RootElement.GetProperty("status").GetString() == "NeedsContract" &&
          diagnostic.GetProperty("SourcePath").GetString() == "helper.cs" &&
          diagnostic.GetProperty("Start").GetInt32() >= 0 && diagnostic.GetProperty("Length").GetInt32() > 0 &&
          !File.Exists(Path.Combine(unsupportedWorkspace, "studio.project.json")),
        "unsupported helper operation must produce a located NeedsContract outcome without publishing");
}
finally
{
    File.Delete(unsupportedRequestPath);
    Directory.Delete(unsupportedWorkspace, true);
}
string secondProjectRoot = Path.Combine(projectRoot, "IndependentProject");
Directory.CreateDirectory(secondProjectRoot);
Directory.CreateDirectory(Path.Combine(secondProjectRoot, "lib"));
File.Copy(Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"),
    Path.Combine(secondProjectRoot, "lib", "CircuitWeave.Contracts.dll"));
byte[] secondProjectSource = Encoding.UTF8.GetBytes("namespace HlsSmokeSecond { public static class Logic { public static uint Twice(uint value) => unchecked(value + value); } }");
await File.WriteAllBytesAsync(Path.Combine(secondProjectRoot, "second.cs"), secondProjectSource);
await File.WriteAllTextAsync(Path.Combine(secondProjectRoot, "rules.txt"), "second project rules");
await File.WriteAllTextAsync(Path.Combine(secondProjectRoot, "embedded.xml"), "<second />");
string secondProjectPath = Path.Combine(secondProjectRoot, "HlsSmokeSecond.csproj");
await File.WriteAllTextAsync(secondProjectPath, (await File.ReadAllTextAsync(projectPath))
    .Replace("HlsSmoke", "HlsSmokeSecond", StringComparison.Ordinal)
    .Replace("<TargetFramework>net11.0</TargetFramework>", "<TargetFramework>net10.0</TargetFramework>", StringComparison.Ordinal)
    .Replace("logic.cs", "second.cs", StringComparison.Ordinal)
    .Replace("<Compile Include=\"helper.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"other.cs\" />", "", StringComparison.Ordinal));
string secondCapturePath = Path.Combine(secondProjectRoot, "capture.json");
TextWriter secondCaptureOriginal = Console.Out;
using var secondCaptureOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int secondCaptureExit;
try
{
    Console.SetOut(secondCaptureOutput);
    secondCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", secondProjectPath,
        "--tfm", "net10.0", "--configuration", "Release", "--reference-pack", referencePack10, "--output", secondCapturePath]);
}
finally { Console.SetOut(secondCaptureOriginal); }
Check(secondCaptureExit == 0, "a second independent SDK project must capture successfully under the same bounded profile");
CSharpHlsProjectCaptureResultV1 secondProjectCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(secondCapturePath), captureReadOptions)!;
Check(secondProjectCapture.TargetFramework == "net10.0" && secondProjectCapture.Snapshot.MetadataReferences.All(r =>
        r.Path.StartsWith("refs/net10.0/", StringComparison.Ordinal) ||
        r.Path == "refs/project/lib/CircuitWeave.Contracts.dll") &&
      secondProjectCapture.Snapshot.Defines.Contains("NET10_0_OR_GREATER") &&
      !secondProjectCapture.Snapshot.Defines.Contains("NET11_0_OR_GREATER"),
    "second TFM capture must use the exact net10.0 reference pack and SDK-generated compatibility symbols");
var secondInputs = new PinnedRoslynCandidateInputs(secondProjectCapture.Snapshot.PrimarySourcePath,
    secondProjectCapture.Snapshot.AssemblyName,
    secondProjectCapture.Snapshot.Sources.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray(),
    secondProjectCapture.Snapshot.MetadataReferences.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray(),
    secondProjectCapture.Snapshot.Defines, secondProjectCapture.Configuration,
    secondProjectCapture.TargetFramework, secondProjectCapture.ProjectSha256,
    secondProjectCapture.Snapshot.Coverage, secondProjectCapture.Snapshot.CompileItemMode);
string secondDigest = secondInputs.ComputeInputsDigest(hlsToolchain);
int secondDeclarationStart = Encoding.UTF8.GetString(secondProjectSource).IndexOf("public static uint Twice", StringComparison.Ordinal);
int secondDeclarationLength = Encoding.UTF8.GetString(secondProjectSource).IndexOf(';', secondDeclarationStart) - secondDeclarationStart + 1;
var secondSet = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, secondDigest,
    [new("hls-smoke-twice", "HlsSmokeSecond", "second.cs", Sha(secondProjectSource), secondDeclarationStart,
        secondDeclarationLength, "HlsSmokeSecond.Logic", "Twice", "method", 0, ["System.UInt32"], "System.UInt32",
        "hls_twice", "hls-smoke-twice", 32, "unsigned", "wrap", 0, 1)]);
var secondRequest = positiveRequest with
{
    Configuration = secondProjectCapture.Configuration,
    Snapshot = secondProjectCapture.Snapshot with { GeneratorInputs = null },
    Root = new CSharpHlsRootSelectorV1("HlsSmokeSecond.Logic", "Twice", ["System.UInt32"], "System.UInt32"),
    Intent = new CSharpHlsIntentV1("hls_twice", "hls-smoke-twice", 32, "unsigned"),
    Companion = new(Sha(CSharpHlsCompanionSchemas.SerializeCanonical(secondSet)),
        Convert.ToBase64String(CSharpHlsCompanionSchemas.SerializeCanonical(secondSet)))
};
string secondRequestPath = Path.Combine(secondProjectRoot, "request.json");
string secondWorkspace = Path.Combine(secondProjectRoot, "publication");
Directory.CreateDirectory(secondWorkspace);
byte[] secondRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(secondRequest);
await File.WriteAllBytesAsync(secondRequestPath, secondRequestBytes);
TextWriter secondProducerOriginal = Console.Out;
using var secondProducerOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int secondProduceExit;
try
{
    Console.SetOut(secondProducerOutput);
    secondProduceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", secondRequestPath,
        "--request-sha256", Sha(secondRequestBytes), "--workspace", secondWorkspace,
        "--producer-image-sha256", producerImageShaForTests,
        "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests]);
}
finally { Console.SetOut(secondProducerOriginal); }
Check(secondProduceExit == 0 && File.Exists(Path.Combine(secondWorkspace, "studio.project.json")),
    "a second independent project must pass capture, exact root resolution and single-root publication");
using JsonDocument secondProducerReceipt = JsonDocument.Parse(secondProducerOutput.ToString());
JsonElement secondReceiptView = secondProducerReceipt.RootElement.GetProperty("receipt");
JsonElement secondPublishedRoot = secondReceiptView.GetProperty("designIndex").GetProperty("roots").EnumerateArray().Single();
using JsonDocument secondStudioManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(
    Path.Combine(secondWorkspace, "studio.project.json")));
JsonElement secondArtifacts = secondStudioManifest.RootElement.GetProperty("artifacts");
Check(secondPublishedRoot.GetProperty("rootId").GetString() == "hls-smoke-twice" &&
      secondPublishedRoot.GetProperty("status").GetString() == "CandidateHwirPublished" &&
      secondPublishedRoot.GetProperty("canonicalHwirSha256").GetString()?.Length == 64 &&
      secondReceiptView.GetProperty("sourceClassification").GetProperty("fileCount").GetInt32() == 1 &&
      secondArtifacts.EnumerateArray().Any(artifact => artifact.GetProperty("id").GetString() == "csharp-hls-design-index") &&
      secondArtifacts.EnumerateArray().Any(artifact => artifact.GetProperty("id").GetString() == "csharp-hls-source-classification"),
    "second TFM project publication must contain its candidate HWIR identity and bounded source-classification index");
Directory.Delete(projectRoot, true);
Console.WriteLine("CW-INT-05 real DI + cancellation/refusal: Passed; pinned RTL: " +
    (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath)
        ? "firtool 1.160.0 candidate emitted" : "NotRun") + "; independent verifier: NotRun");

string ownedParent = Path.Combine(Path.GetTempPath(), "cw-int05-inspect-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(ownedParent);
try
{
    const string pin1 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string pin2 = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    const string pin3 = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    var toolchain = new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0",
        "hwp-scalar-v1", "circt");
    var session = new HardwareBuildSessionFactory().Create(ownedParent, toolchain,
        pin1, pin2, pin3);
    var stages = Enum.GetValues<CompilationStage>()
        .Select(stage => new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
            "No production compile or independent evidence executed.")).ToArray();
    var receipt = HardwareBuildReceiptCodec.Publish(session, "candidate", stages, false);
    string currentToolchainFile = Path.Combine(ownedParent, "current-toolchain.json");
    File.WriteAllBytes(currentToolchainFile,
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(toolchain));
    byte[] before = File.ReadAllBytes(receipt.Path);

    var inspectArgs = new[]
    {
        "pipeline", "inspect",
        "--session", session.WorkspaceRoot,
        "--session-sha256", session.OwnedReceiptSha256!,
        "--stage-sha256", receipt.ReceiptSha256,
        "--source-sha256", pin1,
        "--lock-sha256", pin2,
        "--target-sha256", pin3,
        "--toolchain-file", currentToolchainFile
    };
    TextWriter original = Console.Out;
    using var captured = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int exit;
    try
    {
        Console.SetOut(captured);
        exit = await CircuitWeave.Cli.Program.Main(inspectArgs);
    }
    finally
    {
        Console.SetOut(original);
    }
    Check(exit == 2 &&
        captured.ToString().Contains("\"status\":\"RequiresExecution\"", StringComparison.Ordinal) &&
        captured.ToString().Contains("\"reusableForExecution\":false", StringComparison.Ordinal) &&
        File.ReadAllBytes(receipt.Path).AsSpan().SequenceEqual(before),
        "read-only CLI inspection must not imply a cache hit or mutate stage receipts");

    inspectArgs[9] = pin2; // Mutate --source-sha256 only.
    captured.GetStringBuilder().Clear();
    try
    {
        Console.SetOut(captured);
        exit = await CircuitWeave.Cli.Program.Main(inspectArgs);
    }
    finally
    {
        Console.SetOut(original);
    }
    Check(exit == 2 &&
        captured.ToString().Contains("\"status\":\"InputsInvalidated\"", StringComparison.Ordinal) &&
        captured.ToString().Contains("sourceInputs", StringComparison.Ordinal),
        "CLI inspection must report changed source pin, never a validated replay");
    Console.WriteLine("CW-INT-05 pinned CLI inspection: observation/invalidated; no native tools run");
}
finally
{
    Directory.Delete(ownedParent, recursive: true); // Test-owned temp sandbox only.
}

sealed class FixtureRoslynGeneratorSandboxHost(RoslynGeneratorSandboxResult result) : IRoslynGeneratorSandboxHost
{
    public Task<RoslynGeneratorSandboxResult> ExecuteAsync(RoslynGeneratorSandboxRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.RequestDigest != result.RequestDigest)
            return Task.FromException<RoslynGeneratorSandboxResult>(new InvalidDataException("Fixture request digest mismatch."));
        return Task.FromResult(result);
    }
}
