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
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack, "--output", capturedProjectPath]);
}
finally { Console.SetOut(captureOutputOriginal); }
Check(captureExit == 0 && File.Exists(capturedProjectPath),
    "restricted SDK project capture must produce a pinned snapshot for explicit Compile items");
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
Check(packageAnalyzerCapture.Snapshot.GeneratorInputs?.Analyzers.Single() is { } capturedAnalyzer &&
      capturedAnalyzer.Path == "analyzers/packages/Example.Dependency/1.0.0/" + packageAnalyzerPath &&
      capturedAnalyzer.Sha256 == Sha(packageDll) && Convert.FromBase64String(capturedAnalyzer.Base64).SequenceEqual(packageDll) &&
      packageAnalyzerCapture.Snapshot.MetadataReferences.All(reference => !reference.Path.StartsWith("analyzers/", StringComparison.Ordinal)),
    "selected NuGet analyzer bytes and package identity must be pinned in a separate generator-input category");
byte[] loadedRoslynBytes = await File.ReadAllBytesAsync(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location);
var generatorHostPins = new CSharpHlsGeneratorSandboxHostPinsV1(
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.HostPinsSchema,
    new("roslyn", Sha(loadedRoslynBytes)), new("runtime", Sha("runtime-pin"u8.ToArray())),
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
RoslynGeneratorSandboxRequest frozenGeneratorRequest = RoslynGeneratorSandboxRequestJsonV1.Read(
    frozenGeneratorRequestBytes, Sha(frozenGeneratorRequestBytes));
using JsonDocument generatorRequestReceipt = JsonDocument.Parse(generatorRequestOutput.ToString());
Check(generatorRequestExit == 0 && generatorRequestReceipt.RootElement.GetProperty("execution").GetString() == "NotRun" &&
      frozenGeneratorRequest.Analyzers.Length == 1 && frozenGeneratorRequest.Sources.Length == packageAnalyzerCapture.Snapshot.Sources.Count &&
      frozenGeneratorRequest.References.Length == packageAnalyzerCapture.Snapshot.MetadataReferences.Count &&
      JsonDocument.Parse(frozenGeneratorRequest.Profile.Bytes).RootElement.GetProperty("optimizationLevel").GetString() == "debug" &&
      frozenGeneratorRequest.AdditionalFiles.Length == packageAnalyzerCapture.Snapshot.GeneratorInputs!.AdditionalFiles.Count &&
      frozenGeneratorRequest.AnalyzerConfigs.Length == packageAnalyzerCapture.Snapshot.GeneratorInputs.AnalyzerConfigs.Count &&
      frozenGeneratorRequest.EmbeddedFiles.Length == packageAnalyzerCapture.Snapshot.GeneratorInputs.EmbeddedFiles.Count &&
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
Check(generatedTargetFrameworkCaptureExit == 2 && !File.Exists(generatedTargetFrameworkCapturePath),
    "SDK capture must refuse implicit TargetFrameworkAttribute source generation until generated Compile inputs are observed");
string sdkDefaultProjectPath = Path.Combine(projectRoot, "SdkDefaults.csproj");
string sdkDefaultProject = (await File.ReadAllTextAsync(projectPath))
    .Replace("<EnableDefaultCompileItems>false</EnableDefaultCompileItems>",
        "<EnableDefaultCompileItems>true</EnableDefaultCompileItems>", StringComparison.Ordinal)
    .Replace("<Compile Include=\"logic.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"helper.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"other.cs\" />", "", StringComparison.Ordinal);
await File.WriteAllTextAsync(sdkDefaultProjectPath, sdkDefaultProject);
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
    "bounded SDK capture must recursively capture same-TFM ProjectReference compilation nodes");
CSharpHlsProjectCaptureResultV1 projectGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(projectGraphCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 childGraphNode = projectGraphCapture.Snapshot.ProjectReferences!.Single();
Check(childGraphNode.AssemblyName == "HlsChild" && childGraphNode.TargetFramework == "net11.0" &&
      childGraphNode.Configuration == "Debug" && childGraphNode.Sources.Single().Path == "Helper.cs" &&
      childGraphNode.Sources.Single().Sha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Helper.cs"))) &&
      childGraphNode.ProjectSha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Child.csproj"))),
    "ProjectReference node must bind child project, TFM/configuration and exact source bytes");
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
string generatorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputs(capturedGeneratorInputs);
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
        Path.GetFullPath(Path.Combine(projectCapture.Snapshot.SourceRoot, file.Path["embedded/".Length..])))));
byte[] generatedBySandbox = "namespace GeneratedFixture;"u8.ToArray();
var sandboxOutput = new RoslynGeneratedSource("Fixture.g.cs", generatedBySandbox, Sha(generatedBySandbox),
    "Fixture.Generator.Image::Fixture.Generator", sandboxAnalyzer.SandboxRelativePath, sandboxAnalyzer.Sha256);
byte[] sandboxRequestDocument = RoslynGeneratorSandboxRequestJsonV1.SerializeCanonical(sandboxRequest);
var sandboxResult = new RoslynGeneratorSandboxResult(sandboxRequest.RequestDigest, 0, false, false,
    Sha("fixture-worker-stdout"u8.ToArray()), Sha("fixture-worker-stderr"u8.ToArray()),
    [sandboxOutput], SandboxReceipt(sandboxRequest));
CSharpHlsGeneratedSourceManifestV1 generatedManifest = await CSharpHlsGeneratedSourceManifestV1.ObserveAsync(
    new FixtureRoslynGeneratorSandboxHost(sandboxResult), sandboxRequestDocument, Sha(sandboxRequestDocument), observerInputSnapshotDigest);
byte[] generatedManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(generatedManifest);
CSharpHlsGeneratedSourceManifestV1 parsedGeneratedManifest = CSharpHlsGeneratedSourceManifestV1.Read(
    generatedManifestBytes, Sha(generatedManifestBytes), observerInputSnapshotDigest, sandboxRequest);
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
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorInputs,
    Snapshot = generatedSnapshot,
    Companion = new(Sha(generatedBoundCompanion), Convert.ToBase64String(generatedBoundCompanion))
};
byte[] generatedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(generatedRequest);
CSharpHlsRequestResultV2 generatedRequestRead = CSharpHlsRequestReaderV2.Read(
    generatedRequestBytes, Sha(generatedRequestBytes));
Check(generatedRequestRead.Status == "Ready" && generatedRequestRead.SnapshotDigest == generatedSnapshotDigest &&
      generatedRequestRead.Inputs?.ComputeInputsDigest(hlsToolchain) == generatedSnapshotDigest,
    "request v5 must bind captured generator inputs and generated-source lineage in its compiler snapshot digest");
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
            "--request-sha256", Sha(generatedRequestBytes), "--workspace", generatedWorkspace]);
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
        SourceRoot = @"C:\cw-hls\graph-fixture\child"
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
        { Status: "Refused", Code: "CWHLS1017" },
    "request v4 must classify per-project generator lineage as unsupported until each project compilation has its own observer pin");
string graphRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-project-graph-" + Guid.NewGuid().ToString("N") + ".json");
string graphWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-project-graph-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(graphWorkspace);
try
{
    await File.WriteAllBytesAsync(graphRequestPath, graphRequestBytes);
    TextWriter graphOutputOriginal = Console.Out;
    using var graphOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int graphProducerExit;
    try
    {
        Console.SetOut(graphOutput);
        graphProducerExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", graphRequestPath,
            "--request-sha256", Sha(graphRequestBytes), "--workspace", graphWorkspace]);
    }
    finally { Console.SetOut(graphOutputOriginal); }
    Check(graphProducerExit == 0 && graphOutput.ToString().Contains(graphSnapshotDigest, StringComparison.Ordinal),
        "CLI producer must lower and publish an SDK-captured project graph request: " + graphOutput);
    JsonElement graphReceipt = JsonDocument.Parse(graphOutput.ToString()).RootElement;
    string graphManifestPath = graphReceipt.GetProperty("publication").GetString()!;
    using JsonDocument graphManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(graphManifestPath));
    JsonElement graphArtifacts = graphManifest.RootElement.GetProperty("artifacts");
    string graphIndexArtifactPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        graphArtifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-design-index")
            .GetProperty("relativePath").GetString()!);
    CSharpHlsDesignIndexV1 graphDesignIndex = CSharpHlsDesignIndexCodecV1.Parse(
        await File.ReadAllBytesAsync(graphIndexArtifactPath));
    string expectedChildCompilerPath = "project/" + graphChild.ProjectId + "/Helper.cs";
    CSharpHlsDesignIndexEntryV1 childRootEntry = graphDesignIndex.Roots.Single(root => root.RootId == "hls-child-add");
    Check(childRootEntry is
              { Status: "CandidateHwirPublished", SourcePath: var childRootPath } && childRootPath == expectedChildCompilerPath &&
          childRootEntry.SourceHwirMappings.Any(mapping =>
              mapping.SourcePath == expectedChildCompilerPath && mapping.SourceSymbol == "HlsChild.Helper.Add"),
        "a companion root owned by a referenced assembly must resolve, lower and retain its exact child source mapping");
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
    Check(graphCaptured.RootElement.GetProperty("files").GetArrayLength() == graphSnapshot.Sources.Count + graphChild.Sources.Count &&
          graphCaptured.RootElement.GetProperty("files").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == @"C:\cw-hls\graph-fixture\child\Helper.cs"),
        "Studio publication must include child project source bytes under their captured source root");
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
            "--request-sha256", Sha(sdkDefaultRequestBytes), "--workspace", sdkDefaultWorkspace]);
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
    TextWriter originalOutput = Console.Out;
    using var positiveOutput = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int positiveExit;
    try
    {
        Console.SetOut(positiveOutput);
        positiveExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce", "--request", positiveRequestPath,
            "--request-sha256", Sha(positiveBytes), "--workspace", publicationWorkspace]);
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
            "--request-sha256", Sha(badPinnedRequest), "--workspace", publicationWorkspace]);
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
            receiptView.GetProperty("rtl").GetRawText() + " roots=" + receiptView.GetProperty("rootResolution").GetRawText());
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
              r.RtlMapping == "Unmapped" && artifacts.EnumerateArray().Any(a =>
              a.GetProperty("id").GetString() == r.DesignArtifactId && a.GetProperty("kind").GetString() == "hardwareIr" &&
              a.GetProperty("sha256").GetString() == r.DesignArtifactSha256)),
        "one publication must index each independent root to a SHA-pinned canonical HWIR artifact and preserve refused roots");
    bool nativeFirtoolEnabled = OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath);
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
            "--request-sha256", Sha(unsupportedBytes), "--workspace", unsupportedWorkspace]);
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
        "--request-sha256", Sha(secondRequestBytes), "--workspace", secondWorkspace]);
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
