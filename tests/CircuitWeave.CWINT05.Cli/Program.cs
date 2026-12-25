using CircuitWeave.Cli;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Contracts;
using CircuitWeave.Bindings;
using CircuitWeave.HWIR;
using CircuitWeave.Backend.Circt;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.Verification;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Reflection;

if (args is ["--local-source-text"])
{
    LocalSourceTextChecks.Run();
    Console.WriteLine("Local source text checks PASS");
    return;
}

if (args is ["--scalar-approval-document"])
{
    ScalarApprovalDocumentChecks.Run();
    Console.WriteLine("Scalar selection document checks PASS");
    return;
}

if (args is ["--capture-asset-growth"])
{
    CaptureAssetGrowthChecks.Run();
    Console.WriteLine("Capture asset growth checks PASS");
    return;
}

if (args is ["--scalar-resume-selection"])
{
    ScalarResumeSelectionChecks.Run();
    Console.WriteLine("Scalar resume selection checks PASS");
    return;
}

if (args is ["--capture-asset-length"])
{
    CaptureAssetLengthChecks.Run();
    Console.WriteLine("Capture asset length checks PASS");
    return;
}

if (args is ["--editorconfig-access"])
{
    EditorConfigAccessChecks.Run();
    Console.WriteLine("EditorConfig access checks PASS");
    return;
}

if (args is ["--editorconfig-probes"])
{
    EditorConfigProbeChecks.Run();
    Console.WriteLine("EditorConfig ancestry probe checks PASS");
    return;
}

if (args is ["--generator-inventory-checks"])
{
    GeneratorInventoryChecks.Run();
    Console.WriteLine("Generator inventory checks PASS");
    return;
}

if (args is ["--capability-child"])
{
    Environment.ExitCode = await CSharpHlsProduceCommand.RunAsync(["csharp-hls", "produce", "--committed-response-capability"]);
    return;
}

if (args is ["--delivery-key-child"])
{
    DeliveryPipeChecks.Child();
    return;
}
if (args is ["--delivery-pipe"])
{
    DeliveryPipeChecks.Run();
    return;
}

if (args is ["--compile-service-checks"])
{
    CompileServiceChecks.Run();
    Console.WriteLine("Compile service checks PASS");
    return;
}

if (args is ["--emit-committed-frame"])
{
    CommittedFrameChecks.Emit();
    return;
}
if (args is ["--committed-frame"])
{
    CommittedFrameChecks.Run();
    return;
}
if (args is ["--policy-refusal-v3"] || args is ["--policy-refusal-v3", _])
{
    PolicyRefusalChecks.Run(args.Length == 2 ? args[1] : null);
    return;
}
if (args is ["--policy-preflight-v2"])
{
    await RunPolicyPreflightChecks.Run();
    return;
}

CompileServiceChecks.Run();

static void Check(bool passed, string message)
{
    if (!passed) throw new InvalidOperationException("CW-INT-05 integration: " + message);
}

static async Task<(int ExitCode, string Output, string Error)> RestoreProjectAsync(string projectPath)
{
    using System.Diagnostics.Process process = new()
    {
        StartInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(projectPath))!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        }
    };
    process.StartInfo.ArgumentList.Add("restore");
    process.StartInfo.ArgumentList.Add(Path.GetFullPath(projectPath));
    process.StartInfo.ArgumentList.Add("--ignore-failed-sources");
    process.StartInfo.ArgumentList.Add("-p:RestoreIgnoreFailedSources=true");
    process.StartInfo.ArgumentList.Add("-p:NuGetAudit=false");
    if (!process.Start()) throw new InvalidOperationException("Unable to start the pinned SDK restore fixture.");
    Task<string> stdout = process.StandardOutput.ReadToEndAsync();
    Task<string> stderr = process.StandardError.ReadToEndAsync();
    using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(60));
    try { await process.WaitForExitAsync(timeout.Token); }
    catch (OperationCanceledException)
    {
        try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        throw new InvalidOperationException("netstandard test fixture restore exceeded 60 seconds.");
    }
    return (process.ExitCode, await stdout, await stderr);
}

CSharpHlsNuGetBuildEffectProfileV1 noAddedNuGetEffectProfile = new(
    CSharpHlsNuGetBuildEffectProfileCodecV1.Schema,
    CSharpHlsNuGetBuildEffectProfileCodecV1.ProfileId,
    [CSharpHlsNuGetBuildEffectProfileCodecV1.Pin("5.9.0")],
    CSharpHlsNuGetBuildEffectProfileCodecV1.RuleVersionPropertyNames.Select(name =>
        new CSharpHlsNuGetBuildPropertyV1(name, "")).ToArray(),
    "false", "", "", 0, CSharpHlsNuGetBuildEffectProfileCodecV1.Status, [], []);
CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(noAddedNuGetEffectProfile);
bool rejectedNuGetBuildEffectMutation = false;
string? retainedPublicationStdout = null;
try
{
    CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(noAddedNuGetEffectProfile with
    {
        Packages = [noAddedNuGetEffectProfile.Packages.Single() with { TargetsSha256 = new string('0', 64) }]
    });
}
catch (InvalidDataException) { rejectedNuGetBuildEffectMutation = true; }
Check(rejectedNuGetBuildEffectMutation,
    "NuGet build-effect profile must refuse a target hash change instead of claiming an unchanged input profile");
bool rejectedNuGetBuildEffectInput = false;
try
{
    CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(noAddedNuGetEffectProfile with
    {
        RuleVersionProperties = noAddedNuGetEffectProfile.RuleVersionProperties.Select(property =>
            property.Name == CSharpHlsNuGetBuildEffectProfileCodecV1.RuleVersionPropertyNames[0]
                ? property with { Value = "5.9" } : property).ToArray()
    });
}
catch (InvalidDataException) { rejectedNuGetBuildEffectInput = true; }
Check(rejectedNuGetBuildEffectInput,
    "NuGet build-effect profile must refuse a selected analyzer configuration until its package input is captured");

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

static byte[] BuildFixtureDiagnosticAnalyzerImage()
{
    string source = "using System.Collections.Immutable; using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.Diagnostics; [DiagnosticAnalyzer(LanguageNames.CSharp)] public sealed class FixtureDiagnosticAnalyzer : DiagnosticAnalyzer { public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray<DiagnosticDescriptor>.Empty; public override void Initialize(AnalysisContext context) { } }";
    string[] trusted = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    Microsoft.CodeAnalysis.MetadataReference[] references = trusted.Append(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location)
        .Where(File.Exists).Distinct(StringComparer.Ordinal)
        .Select(path => (Microsoft.CodeAnalysis.MetadataReference)Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(path)).ToArray();
    Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
        "Fixture.DiagnosticAnalyzer", [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source)], references,
        new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
    using MemoryStream image = new();
    Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
    if (!emitted.Success) throw new InvalidOperationException("Fixture diagnostic analyzer image did not compile: " +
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
byte[] positiveSource = Encoding.UTF8.GetBytes("""
using CircuitWeave.Contracts;
namespace HlsSmoke
{
public static class Logic
{
[HwClocked("clk")] public static uint Tick(uint a) => a;
[HwCombinational] public static uint Future([HwWidth(32)] uint a) => a;
public static uint Add(uint a, uint b) => a <= b ? Helper.Add(a, b) : a;
public static uint Subtract(uint a, uint b) => unchecked(a - b);
public static uint NotEqual(uint a, uint b) => a != b ? a : b;
public static uint Divide(uint a, uint b) => a / b;
}
[HwModule("FutureModule")][HwIgnore("")]
public static class FutureType
{
[HwCombinational] public static uint Run(uint a) => a;
[HwRegister(8)] public static int State;
}
}
""");
byte[] helperSource = Encoding.UTF8.GetBytes("""
#if NETCOREAPP1_0_OR_GREATER
namespace HlsSmoke
{
internal static class Helper
{
internal static uint Add(uint a, uint b) => unchecked(a + b);
}
}
#else
#error SDK compatibility defines were not captured exactly.
#endif
""");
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
string exactGeneratorCrosswalkRoot = Path.Combine(projectRoot, "exact-generator-crosswalk");
string exactGeneratorProjectRoot = Path.Combine(exactGeneratorCrosswalkRoot, "GeneratorInputs");
string exactGeneratorEvidenceRoot = Path.Combine(exactGeneratorCrosswalkRoot, "evidence");
string exactGeneratorSdkDirectory = Path.Combine(exactGeneratorCrosswalkRoot, "dotnet", "sdk", "11.0.100");
Directory.CreateDirectory(exactGeneratorProjectRoot);
Directory.CreateDirectory(exactGeneratorEvidenceRoot);
Directory.CreateDirectory(exactGeneratorSdkDirectory);
string exactGeneratorInputsDirectory = Path.Combine(exactGeneratorProjectRoot, "inputs");
Directory.CreateDirectory(exactGeneratorInputsDirectory);
var exactGeneratorFixtureInputs = new (string Kind, string ItemType, string Category, string FileName, string Content)[]
{
    ("analyzer", "Analyzer", "analyzers/project", "FixtureAnalyzer.dll", "analyzer bytes"),
    ("additional-file", "AdditionalFiles", "additional", "a.rules", ""),
    ("additional-file", "AdditionalFiles", "additional", "z.rules", "rule bytes"),
    ("analyzer-config", "AnalyzerConfigFiles", "analyzer-configs", "project.editorconfig", "config bytes"),
    ("embedded-file", "EmbeddedFiles", "embedded", "embedded.xml", "embedded bytes")
};
var exactGeneratorInputFiles = exactGeneratorFixtureInputs.Select((item, index) =>
{
    byte[] bytes = Encoding.UTF8.GetBytes(item.Content);
    string physicalPath = Path.Combine(exactGeneratorInputsDirectory, item.FileName);
    File.WriteAllBytes(physicalPath, bytes);
    string capturedPath = item.Category + "/inputs/" + item.FileName;
    CSharpHlsSnapshotFileV1 captured = new(capturedPath, Sha(bytes), Convert.ToBase64String(bytes));
    string evidenceRelativePath = "generator-inputs/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".bin";
    string evidencePath = Path.Combine(exactGeneratorEvidenceRoot, evidenceRelativePath.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(evidencePath)!);
    File.WriteAllBytes(evidencePath, bytes);
    var evaluated = new CSharpHlsExactCaptureBindingV1.EvaluationInput(physicalPath,
        item.ItemType + "/inputs/" + item.FileName, "generator-input", index, bytes.LongLength, Sha(bytes), evidenceRelativePath);
    return (Fixture: item, Captured: captured, Evaluated: evaluated, PhysicalPath: physicalPath, Bytes: bytes);
}).ToArray();
CSharpHlsGeneratorInputCaptureV1 exactGeneratorCaptureInputs = new(
    exactGeneratorInputFiles.Where(file => file.Fixture.ItemType == "Analyzer").Select(file => file.Captured).ToArray(),
    exactGeneratorInputFiles.Where(file => file.Fixture.ItemType == "AdditionalFiles").Select(file => file.Captured).ToArray(),
    exactGeneratorInputFiles.Where(file => file.Fixture.ItemType is "AnalyzerConfigFiles" or "EditorConfigFiles").Select(file => file.Captured).ToArray(),
    exactGeneratorInputFiles.Where(file => file.Fixture.ItemType == "EmbeddedFiles").Select(file => file.Captured).ToArray());
JsonElement exactGeneratorLineage = JsonSerializer.SerializeToElement(new
{
    schema = "hardwarebridge.csharp-hls-generator-lineage/v1",
    inputStatus = "Pinned",
    inputs = exactGeneratorInputFiles.Select((file, index) => new
    {
        kind = file.Fixture.Kind,
        itemType = file.Fixture.ItemType,
        include = "inputs/" + file.Fixture.FileName,
        path = file.PhysicalPath,
        inputId = file.PhysicalPath,
        sha256 = Sha(file.Bytes),
        byteLength = file.Bytes.LongLength,
        order = exactGeneratorInputFiles.Take(index).Count(previous => previous.Fixture.ItemType == file.Fixture.ItemType),
        evaluatedMetadata = new Dictionary<string, string>()
    }).ToArray(),
    generatedOutputs = new { status = "EvidenceUnavailable", reason = "Evaluation does not execute generators." },
    zeroOutputObservation = new { status = "EvidenceUnavailable", reason = "Evaluation does not observe generator outputs." }
});
IReadOnlySet<string> exactGeneratorCrosswalked = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
    "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", exactGeneratorLineage,
    exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
    exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
Check(exactGeneratorCrosswalked.Count == exactGeneratorFixtureInputs.Length,
    "exact evaluation v2 per-node generator input identities must byte-crosswalk all Core analyzer/additional/config/embedded inputs, including zero-byte auxiliary files");
Console.WriteLine("CW-INT-05 exact evaluation v2 generator input crosswalk: byte identities and canonical order pinned");

JsonObject exactGeneratorTamperedLineage = JsonNode.Parse(exactGeneratorLineage.GetRawText())!.AsObject();
exactGeneratorTamperedLineage["inputs"]![0]!["sha256"] = new string('0', 64);
bool exactGeneratorTamperRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", JsonSerializer.SerializeToElement(exactGeneratorTamperedLineage),
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorTamperRefused = true; }
Check(exactGeneratorTamperRefused,
    "exact evaluation v2 generator input crosswalk must refuse a changed analyzer input digest");

JsonObject exactGeneratorFalseZeroLineage = JsonNode.Parse(exactGeneratorLineage.GetRawText())!.AsObject();
exactGeneratorFalseZeroLineage["zeroOutputObservation"]!["status"] = "NotApplicable";
bool exactGeneratorFalseZeroRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", JsonSerializer.SerializeToElement(exactGeneratorFalseZeroLineage),
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorFalseZeroRefused = true; }
Check(exactGeneratorFalseZeroRefused,
    "exact evaluation EvidenceUnavailable must never be treated as a zero-output observation");

JsonObject exactGeneratorReorderedLineage = JsonNode.Parse(exactGeneratorLineage.GetRawText())!.AsObject();
JsonArray exactGeneratorReorderedRows = exactGeneratorReorderedLineage["inputs"]!.AsArray();
JsonObject exactGeneratorFirstAuxiliary = exactGeneratorReorderedRows[1]!.DeepClone().AsObject();
JsonObject exactGeneratorSecondAuxiliary = exactGeneratorReorderedRows[2]!.DeepClone().AsObject();
exactGeneratorFirstAuxiliary["order"] = 1;
exactGeneratorSecondAuxiliary["order"] = 0;
exactGeneratorReorderedRows[1] = exactGeneratorSecondAuxiliary;
exactGeneratorReorderedRows[2] = exactGeneratorFirstAuxiliary;
bool exactGeneratorOrderRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", JsonSerializer.SerializeToElement(exactGeneratorReorderedLineage),
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorOrderRefused = true; }
Check(exactGeneratorOrderRefused,
    "exact evaluation v2 must refuse generator input order that differs from the canonical Core capture ordering");

JsonObject exactGeneratorMetadataLineage = JsonNode.Parse(exactGeneratorLineage.GetRawText())!.AsObject();
exactGeneratorMetadataLineage["inputs"]![0]!["evaluatedMetadata"]!["CustomMetadata"] = "unrepresented";
bool exactGeneratorMetadataRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", JsonSerializer.SerializeToElement(exactGeneratorMetadataLineage),
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorMetadataRefused = true; }
Check(exactGeneratorMetadataRefused,
    "exact evaluation v2 must refuse item metadata that the Core capture/request wire does not retain");

CSharpHlsGeneratorInputCaptureV1 exactGeneratorDependencyCapture = exactGeneratorCaptureInputs with
{
    AnalyzerDependencies = [new("analyzers/dependencies/Analyzer.Dependency.dll", Sha("dependency"u8.ToArray()), Convert.ToBase64String("dependency"u8.ToArray()))]
};
bool exactGeneratorDependencyRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", exactGeneratorLineage,
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorDependencyCapture,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorDependencyRefused = true; }
Check(exactGeneratorDependencyRefused,
    "exact evaluation v2 must refuse analyzer dependency bytes absent from evaluated per-node items");

CSharpHlsGeneratorInputCaptureV1 exactGeneratorNuGetEffectsCapture = exactGeneratorCaptureInputs with
{ NuGetBuildEffects = noAddedNuGetEffectProfile };
bool exactGeneratorNuGetEffectsRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", exactGeneratorLineage,
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorNuGetEffectsCapture,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorNuGetEffectsRefused = true; }
Check(exactGeneratorNuGetEffectsRefused,
    "exact evaluation v2 must refuse NuGet analyzer build effects outside the per-node generator-input inventory");

JsonElement exactGeneratorNoInputsLineage = JsonSerializer.SerializeToElement(new
{
    schema = "hardwarebridge.csharp-hls-generator-lineage/v1",
    inputStatus = "NoInputsObserved",
    inputs = Array.Empty<object>(),
    generatedOutputs = new { status = "NotApplicable", reason = "The child node has no analyzer." },
    zeroOutputObservation = new { status = "NotApplicable", reason = "The child node has no analyzer." }
});
Check(CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
    "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2", exactGeneratorNoInputsLineage,
    exactGeneratorProjectRoot, exactGeneratorSdkDirectory, null, [], exactGeneratorEvidenceRoot).Count == 0,
    "exact evaluation v2 must preserve explicit NoInputsObserved for a child project node");
Check(CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
    "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v1", JsonSerializer.SerializeToElement(Array.Empty<object>()),
    exactGeneratorProjectRoot, exactGeneratorSdkDirectory, null, [], exactGeneratorEvidenceRoot).Count == 0,
    "exact evaluation v1 empty generatorLineage remains backward compatible");
bool exactGeneratorLegacyNonemptyRefused = false;
try
{
    _ = CSharpHlsExactCaptureBindingV1.ValidateGeneratorLineageCrosswalk(
        "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v1", JsonSerializer.SerializeToElement(Array.Empty<object>()),
        exactGeneratorProjectRoot, exactGeneratorSdkDirectory, exactGeneratorCaptureInputs,
        exactGeneratorInputFiles.Select(file => file.Evaluated).ToArray(), exactGeneratorEvidenceRoot);
}
catch (InvalidDataException) { exactGeneratorLegacyNonemptyRefused = true; }
Check(exactGeneratorLegacyNonemptyRefused,
    "legacy v1 empty generatorLineage must not be used to bind nonempty captured generator inputs");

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
var sdkRootCandidates = new List<string>();
foreach (string variable in new[] { "DOTNET_ROOT_X64", "DOTNET_ROOT", "DOTNET_ROOT(x86)" })
    if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } configuredRoot)
        sdkRootCandidates.Add(configuredRoot);
foreach (string pathEntry in (Environment.GetEnvironmentVariable("PATH") ?? "")
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
    if (File.Exists(Path.Combine(pathEntry, "dotnet.exe"))) sdkRootCandidates.Add(pathEntry);
string? dotnetRoot = sdkRootCandidates.Select(Path.GetFullPath)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .FirstOrDefault(root => File.Exists(Path.Combine(root, "sdk", "11.0.101", "dotnet.dll")) &&
        Directory.Exists(Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref", "11.0.1", "ref", "net11.0")));
if (dotnetRoot is null)
    throw new InvalidOperationException("CW-INT-05 requires an installed dotnet root containing pinned SDK 11.0.101 and net11 reference pack 11.0.1.");
string referencePack = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref", "11.0.1", "ref", "net11.0");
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
string importedBuildRoot = Path.Combine(Path.GetTempPath(), "cw-hls-approved-import-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(importedBuildRoot);
try
{
string importedBuildProject = Path.Combine(importedBuildRoot, "ImportedBuild.csproj");
await File.WriteAllTextAsync(importedBuildProject, """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup><TargetFramework>net11.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
      <ItemGroup><Compile Include="main.cs"/><Compile Include=".artifacts/hidden.cs"/></ItemGroup>
    </Project>
    """);
string importedBuildProps = Path.Combine(importedBuildRoot, "Directory.Build.props");
string approvedBuildFixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ApprovedDirectoryBuild");
File.Copy(Path.Combine(approvedBuildFixture, "Directory.Build.props"), importedBuildProps);
File.Copy(Path.Combine(approvedBuildFixture, "Directory.Build.targets"), Path.Combine(importedBuildRoot, "Directory.Build.targets"));
await File.WriteAllTextAsync(Path.Combine(importedBuildRoot, "main.cs"), "public static class MainSource { public static int Value => 1; }");

string importReviewOutput = Path.Combine(importedBuildRoot, "import-review.json");
TextWriter importReviewStdoutOriginal = Console.Out;
using var importReviewStdout = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int importReviewExit;
try
{
    Console.SetOut(importReviewStdout);
    importReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", importedBuildProject,
        "--graph-root", importedBuildRoot, "--output", importReviewOutput]);
}
finally { Console.SetOut(importReviewStdoutOriginal); }
Check(importReviewExit == 0 && File.Exists(importReviewOutput),
    "static build-import review must emit its separate bounded review artifact");
using JsonDocument importReviewStatus = JsonDocument.Parse(importReviewStdout.ToString());
Check(!importReviewStatus.RootElement.TryGetProperty("sdkBootstrapInputCount", out _),
    "v1 static import review stdout shape must remain unchanged when no SDK candidate options are supplied");
byte[] importReviewBytes = await File.ReadAllBytesAsync(importReviewOutput);
using JsonDocument importReviewDocument = JsonDocument.Parse(importReviewBytes);
JsonElement importReview = importReviewDocument.RootElement;
Check(importReview.GetProperty("schema").GetString() == "circuitweave.csharp-hls-import-review/v1" &&
      importReview.GetProperty("reviewStatus").GetString() == "Unreviewed" &&
      importReview.GetProperty("admissionStatus").GetString() == "NotAdmitted" &&
      !importReview.GetProperty("evaluationInvoked").GetBoolean() &&
      !importReview.GetProperty("captureProduced").GetBoolean() &&
      !importReview.GetProperty("closureComplete").GetBoolean() &&
      importReview.GetProperty("inputs").EnumerateArray().Any(input =>
          input.GetProperty("path").GetString() == Path.GetFullPath(importedBuildProps) &&
          input.GetProperty("sha256").GetString() == Sha(File.ReadAllBytes(importedBuildProps)) &&
          input.GetProperty("base64").GetString() == Convert.ToBase64String(File.ReadAllBytes(importedBuildProps))) &&
      importReview.GetProperty("facts").EnumerateArray().Any(fact => fact.GetProperty("element").GetString() == "PropertyGroup") &&
      importReview.GetProperty("facts").EnumerateArray().Any(fact => fact.GetProperty("element").GetString() == "Compile"),
    "static import review must pin raw build bytes and disclose line-based effects without admitting or evaluating them");
string importedBuildTargets = Path.Combine(importedBuildRoot, "Directory.Build.targets");
try
{
    await File.WriteAllTextAsync(importedBuildTargets, """
        <Project>
          <ItemGroup Condition="'$(UseBridge)' == 'true'">
            <ProjectReference Update="@(ProjectReference->WithMetadataValue('Filename', 'HardwareBridge.Hwir'))">
              <AdditionalProperties>Configuration=$(BridgeConfig);EnableFeature=$(EnableFeature)</AdditionalProperties>
            </ProjectReference>
            <PackageReference Update="Microsoft.CodeAnalysis" Version="5.12.0" Condition="'$(TargetFramework)' == 'net11.0'" />
          </ItemGroup>
        </Project>
        """);
    string updateReviewOutput = Path.Combine(importedBuildRoot, "import-update-review.json");
    TextWriter updateReviewStdoutOriginal = Console.Out;
    using var updateReviewStdout = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int updateReviewExit;
    try
    {
        Console.SetOut(updateReviewStdout);
        updateReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", importedBuildProject,
            "--graph-root", importedBuildRoot, "--output", updateReviewOutput]);
    }
    finally { Console.SetOut(updateReviewStdoutOriginal); }
    using JsonDocument updateReviewDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(updateReviewOutput));
    JsonElement updateReview = updateReviewDocument.RootElement;
    JsonElement[] updateEdges = updateReview.GetProperty("unresolvedEdges").EnumerateArray()
        .Where(edge => edge.GetProperty("sourcePath").GetString() == Path.GetFullPath(importedBuildTargets)).ToArray();
    Check(updateReviewExit == 0 && updateReview.GetProperty("schema").GetString() == "circuitweave.csharp-hls-import-review/v1" &&
          updateReview.GetProperty("reviewStatus").GetString() == "Unreviewed" &&
          updateReview.GetProperty("admissionStatus").GetString() == "NotAdmitted" &&
          !updateReview.GetProperty("evaluationInvoked").GetBoolean() && !updateReview.GetProperty("captureProduced").GetBoolean() &&
          updateEdges.Any(edge => edge.GetProperty("kind").GetString() == "ProjectReferenceUpdate" &&
              edge.GetProperty("line").GetInt32() == 3 &&
              edge.GetProperty("expression").GetString() == "@(ProjectReference->WithMetadataValue('Filename', 'HardwareBridge.Hwir'))") &&
          updateEdges.Any(edge => edge.GetProperty("kind").GetString() == "PackageReferenceUpdate" &&
              edge.GetProperty("line").GetInt32() == 6 && edge.GetProperty("expression").GetString() == "Microsoft.CodeAnalysis") &&
          updateReview.GetProperty("facts").EnumerateArray().Any(fact =>
              fact.GetProperty("inputPath").GetString() == Path.GetFullPath(importedBuildTargets) &&
              fact.GetProperty("element").GetString() == "AdditionalProperties" &&
              fact.GetProperty("text").GetString() == "Configuration=$(BridgeConfig);EnableFeature=$(EnableFeature)") &&
          updateReview.GetProperty("facts").EnumerateArray().Any(fact =>
              fact.GetProperty("inputPath").GetString() == Path.GetFullPath(importedBuildTargets) &&
              fact.GetProperty("element").GetString() == "ItemGroup" &&
              fact.GetProperty("condition").GetString() == "'$(UseBridge)' == 'true'") &&
          updateReview.GetProperty("facts").EnumerateArray().Any(fact =>
              fact.GetProperty("inputPath").GetString() == Path.GetFullPath(importedBuildTargets) &&
              fact.GetProperty("element").GetString() == "ProjectReference" &&
              fact.GetProperty("attributes").EnumerateArray().Any(attribute =>
                  attribute.GetProperty("name").GetString() == "Update" &&
                  attribute.GetProperty("value").GetString() == "@(ProjectReference->WithMetadataValue('Filename', 'HardwareBridge.Hwir'))")) &&
          updateReview.GetProperty("facts").EnumerateArray().Any(fact =>
              fact.GetProperty("inputPath").GetString() == Path.GetFullPath(importedBuildTargets) &&
              fact.GetProperty("element").GetString() == "PackageReference" &&
              fact.GetProperty("attributes").EnumerateArray().Any(attribute =>
                  attribute.GetProperty("name").GetString() == "Version" && attribute.GetProperty("value").GetString() == "5.12.0") &&
              fact.GetProperty("attributes").EnumerateArray().Any(attribute =>
                  attribute.GetProperty("name").GetString() == "Condition" &&
                  attribute.GetProperty("value").GetString() == "'$(TargetFramework)' == 'net11.0'")),
        "static import review must expose Update selectors and metadata as unresolved edges/facts without evaluating or admitting them");

    byte[] updateReviewBytes = await File.ReadAllBytesAsync(updateReviewOutput);
    string updateReviewSha = Sha(updateReviewBytes);
    string effectCrosswalkOutput = Path.Combine(importedBuildRoot, "import-effect-crosswalk.json");
    TextWriter effectStdoutOriginal = Console.Out;
    using var effectStdout = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int effectExit;
    try
    {
        Console.SetOut(effectStdout);
        effectExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-import-effects", "--review", updateReviewOutput,
            "--review-sha256", updateReviewSha, "--output", effectCrosswalkOutput]);
    }
    finally { Console.SetOut(effectStdoutOriginal); }
    using JsonDocument effectDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(effectCrosswalkOutput));
    JsonElement crosswalk = effectDocument.RootElement;
    JsonElement[] effects = crosswalk.GetProperty("effects").EnumerateArray().ToArray();
    JsonElement projectUpdateEffect = effects.Single(effect => effect.GetProperty("itemType").GetString() == "ProjectReference");
    JsonElement packageUpdateEffect = effects.Single(effect => effect.GetProperty("itemType").GetString() == "PackageReference");
    Check(effectExit == 0 && crosswalk.GetProperty("schema").GetString() == "circuitweave.csharp-hls-import-effect-crosswalk/v1" &&
          crosswalk.GetProperty("reviewSha256").GetString() == updateReviewSha && crosswalk.GetProperty("effectCount").GetInt32() == 2 &&
          crosswalk.GetProperty("reviewStatus").GetString() == "Unreviewed" && crosswalk.GetProperty("admissionStatus").GetString() == "NotAdmitted" &&
          !crosswalk.GetProperty("evaluationInvoked").GetBoolean() && !crosswalk.GetProperty("captureProduced").GetBoolean() &&
          !crosswalk.GetProperty("closureComplete").GetBoolean() &&
          projectUpdateEffect.GetProperty("sourceFileSha256").GetString() == Sha(File.ReadAllBytes(importedBuildTargets)) &&
          projectUpdateEffect.GetProperty("condition").ValueKind == JsonValueKind.Null &&
           projectUpdateEffect.GetProperty("conditionFacts").EnumerateArray().Any(fact =>
               fact.GetProperty("element").GetString() == "ItemGroup" &&
               fact.GetProperty("condition").GetString() == "'$(UseBridge)' == 'true'") &&
          projectUpdateEffect.GetProperty("conditionResult").GetString() == "Unknown" &&
          projectUpdateEffect.GetProperty("matchCardinality").GetString() == "Unknown" &&
          projectUpdateEffect.GetProperty("updateOrder").GetString() == "Unknown" &&
          projectUpdateEffect.GetProperty("directAttributes").EnumerateArray().Any(attribute =>
              attribute.GetProperty("name").GetString() == "Update" &&
              attribute.GetProperty("value").GetString() == "@(ProjectReference->WithMetadataValue('Filename', 'HardwareBridge.Hwir'))") &&
          projectUpdateEffect.GetProperty("childMetadataFacts").EnumerateArray().Any(fact =>
              fact.GetProperty("element").GetString() == "AdditionalProperties" &&
              fact.GetProperty("text").GetString() == "Configuration=$(BridgeConfig);EnableFeature=$(EnableFeature)") &&
          packageUpdateEffect.GetProperty("condition").GetString() == "'$(TargetFramework)' == 'net11.0'" &&
          packageUpdateEffect.GetProperty("conditionResult").GetString() == "Unknown" &&
          packageUpdateEffect.GetProperty("packageResolution").GetString() == "Unknown" &&
          packageUpdateEffect.GetProperty("packageRestoreResult").GetString() == "Unknown" &&
          !crosswalk.GetRawText().Contains("base64", StringComparison.OrdinalIgnoreCase),
        "static Update crosswalk must preserve source facts and Unknown results without embedding full input bytes");

    string staleCrosswalkOutput = Path.Combine(importedBuildRoot, "stale-effect-crosswalk.json");
    TextWriter staleErrorOriginal = Console.Error;
    using var staleError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int staleEffectExit;
    try
    {
        Console.SetError(staleError);
        staleEffectExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-import-effects", "--review", updateReviewOutput,
            "--review-sha256", new string('0', 64), "--output", staleCrosswalkOutput]);
    }
    finally { Console.SetError(staleErrorOriginal); }
    Check(staleEffectExit == 2 && !File.Exists(staleCrosswalkOutput) && staleError.ToString().Contains("CWHLS3014", StringComparison.Ordinal),
        "static Update crosswalk must refuse a stale external review SHA before output creation");

    JsonNode promotedReview = JsonNode.Parse(updateReviewBytes)!;
    promotedReview["reviewStatus"] = "Reviewed";
    byte[] promotedReviewBytes = JsonSerializer.SerializeToUtf8Bytes(promotedReview);
    string promotedReviewPath = Path.Combine(importedBuildRoot, "promoted-import-review.json");
    await File.WriteAllBytesAsync(promotedReviewPath, promotedReviewBytes);
    string promotedCrosswalkOutput = Path.Combine(importedBuildRoot, "promoted-effect-crosswalk.json");
    int promotedEffectExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-import-effects", "--review", promotedReviewPath,
        "--review-sha256", Sha(promotedReviewBytes), "--output", promotedCrosswalkOutput]);
    Check(promotedEffectExit == 2 && !File.Exists(promotedCrosswalkOutput),
        "static Update crosswalk must refuse a promoted review state before output creation");

    JsonNode mismatchedSourceReview = JsonNode.Parse(updateReviewBytes)!;
    JsonObject mismatchedSourceInput = mismatchedSourceReview["inputs"]!.AsArray().Select(node => node!.AsObject())
        .Single(input => input["path"]!.GetValue<string>() == Path.GetFullPath(importedBuildTargets));
    mismatchedSourceInput["base64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes("bytes differ from the pinned source SHA"));
    byte[] mismatchedSourceReviewBytes = JsonSerializer.SerializeToUtf8Bytes(mismatchedSourceReview);
    string mismatchedSourceReviewPath = Path.Combine(importedBuildRoot, "mismatched-source-import-review.json");
    await File.WriteAllBytesAsync(mismatchedSourceReviewPath, mismatchedSourceReviewBytes);
    string mismatchedSourceCrosswalkOutput = Path.Combine(importedBuildRoot, "mismatched-source-effect-crosswalk.json");
    TextWriter mismatchedSourceErrorOriginal = Console.Error;
    using var mismatchedSourceError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int mismatchedSourceExit;
    try
    {
        Console.SetError(mismatchedSourceError);
        mismatchedSourceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-import-effects", "--review", mismatchedSourceReviewPath,
            "--review-sha256", Sha(mismatchedSourceReviewBytes), "--output", mismatchedSourceCrosswalkOutput]);
    }
    finally { Console.SetError(mismatchedSourceErrorOriginal); }
    Check(mismatchedSourceExit == 2 && !File.Exists(mismatchedSourceCrosswalkOutput) &&
          mismatchedSourceError.ToString().Contains("CWHLS3014", StringComparison.Ordinal),
        "static Update crosswalk must refuse source base64 bytes that do not match their pinned length/SHA");

    JsonNode mismatchedProjectReview = JsonNode.Parse(updateReviewBytes)!;
    JsonObject mismatchedProjectRow = mismatchedProjectReview["projects"]!.AsArray()[0]!.AsObject();
    mismatchedProjectRow["sha256"] = new string('0', 64);
    byte[] mismatchedProjectReviewBytes = JsonSerializer.SerializeToUtf8Bytes(mismatchedProjectReview);
    string mismatchedProjectReviewPath = Path.Combine(importedBuildRoot, "mismatched-project-import-review.json");
    await File.WriteAllBytesAsync(mismatchedProjectReviewPath, mismatchedProjectReviewBytes);
    string mismatchedProjectCrosswalkOutput = Path.Combine(importedBuildRoot, "mismatched-project-effect-crosswalk.json");
    TextWriter mismatchedProjectErrorOriginal = Console.Error;
    using var mismatchedProjectError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int mismatchedProjectExit;
    try
    {
        Console.SetError(mismatchedProjectError);
        mismatchedProjectExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-import-effects", "--review", mismatchedProjectReviewPath,
            "--review-sha256", Sha(mismatchedProjectReviewBytes), "--output", mismatchedProjectCrosswalkOutput]);
    }
    finally { Console.SetError(mismatchedProjectErrorOriginal); }
    Check(mismatchedProjectExit == 2 && !File.Exists(mismatchedProjectCrosswalkOutput) &&
          mismatchedProjectError.ToString().Contains("CWHLS3014", StringComparison.Ordinal),
        "static Update crosswalk must refuse a project-row SHA that disagrees with its source input pin");
}
finally
{
    File.Copy(Path.Combine(approvedBuildFixture, "Directory.Build.targets"), importedBuildTargets, overwrite: true);
}
string sdkRootFixture = Path.Combine(importedBuildRoot, "sdk", "11.0.100");
string sdkPropsFixture = Path.Combine(sdkRootFixture, "Sdks", "Microsoft.NET.Sdk", "Sdk", "Sdk.props");
string sdkTargetsFixture = Path.Combine(sdkRootFixture, "Sdks", "Microsoft.NET.Sdk", "Sdk", "Sdk.targets");
string sdkRazorDirectory = Path.Combine(sdkRootFixture, "Sdks", "Microsoft.NET.Sdk.Razor", "Sdk");
Directory.CreateDirectory(Path.GetDirectoryName(sdkPropsFixture)!);
Directory.CreateDirectory(sdkRazorDirectory);
await File.WriteAllTextAsync(sdkPropsFixture, "<Project><PropertyGroup><SdkBootstrap>props</SdkBootstrap></PropertyGroup></Project>");
await File.WriteAllTextAsync(sdkTargetsFixture, "<Project><PropertyGroup><SdkBootstrap>targets</SdkBootstrap></PropertyGroup></Project>");
await File.WriteAllTextAsync(Path.Combine(sdkRazorDirectory, "Sdk.props"), "<Project />");
await File.WriteAllTextAsync(Path.Combine(sdkRazorDirectory, "Sdk.targets"), "<Project />");
string sdkElementProject = Path.Combine(importedBuildRoot, "SdkElements.csproj");
await File.WriteAllTextAsync(sdkElementProject, "<Project><Sdk Name=\"Microsoft.NET.Sdk\"/><Sdk Name=\"Microsoft.NET.Sdk.Razor\" Version=\"11.0.100\"/></Project>");
string sdkReviewOutput = Path.Combine(importedBuildRoot, "sdk-import-review-v2.json");
int sdkReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", sdkElementProject,
    "--graph-root", importedBuildRoot, "--output", sdkReviewOutput, "--sdk-root", sdkRootFixture, "--sdk-version", "11.0.100"]);
using JsonDocument sdkReviewDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(sdkReviewOutput));
JsonElement sdkReview = sdkReviewDocument.RootElement;
JsonElement[] sdkBootstrapRows = sdkReview.GetProperty("sdkBootstrapInputs").EnumerateArray().ToArray();
Check(sdkReviewExit == 0 && sdkReview.GetProperty("schema").GetString() == "circuitweave.csharp-hls-import-review/v2" &&
      sdkReview.GetProperty("reviewStatus").GetString() == "Unreviewed" &&
      sdkReview.GetProperty("admissionStatus").GetString() == "NotAdmitted" &&
      !sdkReview.GetProperty("evaluationInvoked").GetBoolean() && !sdkReview.GetProperty("captureProduced").GetBoolean() &&
      !sdkReview.GetProperty("closureComplete").GetBoolean() && sdkBootstrapRows.Length == 4 &&
      sdkBootstrapRows.Select(row => row.GetProperty("sdkName").GetString()).Distinct(StringComparer.Ordinal).Count() == 2 &&
      sdkBootstrapRows.All(row =>
          Convert.FromBase64String(row.GetProperty("base64").GetString()!).Length == row.GetProperty("bytes").GetInt32() &&
          Sha(Convert.FromBase64String(row.GetProperty("base64").GetString()!)) == row.GetProperty("sha256").GetString()) &&
      sdkReview.GetProperty("unresolvedEdges").EnumerateArray().Any(edge => edge.GetProperty("kind").GetString() == "ImplicitSdkImport"),
    "versioned static SDK review must pin each declared SDK's immediate props/targets bytes while leaving SDK imports unresolved and not admitted");
string missingSdkTarget = sdkTargetsFixture + ".missing";
File.Delete(sdkTargetsFixture);
string missingSdkReviewOutput = Path.Combine(importedBuildRoot, "sdk-missing-import-review.json");
int missingSdkReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", importedBuildProject,
    "--graph-root", importedBuildRoot, "--output", missingSdkReviewOutput, "--sdk-root", sdkRootFixture, "--sdk-version", "11.0.100"]);
Check(missingSdkReviewExit == 2 && !File.Exists(missingSdkReviewOutput) && !File.Exists(missingSdkTarget),
    "versioned static SDK review must refuse missing immediate SDK bootstrap files without writing a partial report");
await File.WriteAllTextAsync(sdkTargetsFixture, "<Project />");
string escapingSdkProject = Path.Combine(importedBuildRoot, "EscapingSdk.csproj");
await File.WriteAllTextAsync(escapingSdkProject, "<Project Sdk=\"../Outside\" />");
string escapingSdkOutput = Path.Combine(importedBuildRoot, "sdk-escaping-import-review.json");
int escapingSdkExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", escapingSdkProject,
    "--graph-root", importedBuildRoot, "--output", escapingSdkOutput, "--sdk-root", sdkRootFixture, "--sdk-version", "11.0.100"]);
Check(escapingSdkExit == 2 && !File.Exists(escapingSdkOutput),
    "versioned static SDK review must refuse SDK declarations that could escape the explicit SDK root");
// Two byte-identical project instances must retain distinct ownership of local and shared imports.
string ownerAmbiguityRoot = Path.Combine(importedBuildRoot, "OwnerAmbiguity");
string ownerOneDirectory = Path.Combine(ownerAmbiguityRoot, "One");
string ownerTwoDirectory = Path.Combine(ownerAmbiguityRoot, "Two");
Directory.CreateDirectory(ownerOneDirectory);
Directory.CreateDirectory(ownerTwoDirectory);
string ownerOneProject = Path.Combine(ownerOneDirectory, "Same.csproj");
string ownerTwoProject = Path.Combine(ownerTwoDirectory, "Same.csproj");
const string identicalOwnerProject = "<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup><ProjectReference Include=\"../Two/Same.csproj\"/></ItemGroup></Project>";
await File.WriteAllTextAsync(ownerOneProject, identicalOwnerProject);
await File.WriteAllTextAsync(ownerTwoProject, identicalOwnerProject);
string sharedOwnerImport = Path.Combine(ownerAmbiguityRoot, "Directory.Build.props");
string ownerOneImport = Path.Combine(ownerOneDirectory, "Directory.Build.props");
string ownerTwoImport = Path.Combine(ownerTwoDirectory, "Directory.Build.props");
await File.WriteAllTextAsync(sharedOwnerImport, "<Project><PropertyGroup><SharedOwnerMarker>shared</SharedOwnerMarker></PropertyGroup><Import Project=\"$(SharedUnknown)\"/></Project>");
await File.WriteAllTextAsync(ownerOneImport, "<Project><PropertyGroup><LocalOwnerMarker>one</LocalOwnerMarker></PropertyGroup></Project>");
await File.WriteAllTextAsync(ownerTwoImport, "<Project><PropertyGroup><LocalOwnerMarker>two</LocalOwnerMarker></PropertyGroup></Project>");
string ownerAmbiguityOutput = Path.Combine(importedBuildRoot, "owner-ambiguity-review.json");
int ownerAmbiguityExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", ownerOneProject,
    "--graph-root", ownerAmbiguityRoot, "--output", ownerAmbiguityOutput]);
using JsonDocument ownerAmbiguityDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(ownerAmbiguityOutput));
JsonElement ownerAmbiguity = ownerAmbiguityDocument.RootElement;
JsonElement.ArrayEnumerator ownerProjects = ownerAmbiguity.GetProperty("projects").EnumerateArray();
JsonElement[] ownerProjectRows = ownerProjects.ToArray();
string ownerOneSha = Sha(File.ReadAllBytes(ownerOneProject));
string ownerTwoSha = Sha(File.ReadAllBytes(ownerTwoProject));
string[] sharedImportOwners = ownerAmbiguity.GetProperty("inputs").EnumerateArray()
    .Where(input => input.GetProperty("path").GetString() == Path.GetFullPath(sharedOwnerImport))
    .Where(input => input.GetProperty("ownerProjectPath").GetString() == Path.GetFullPath(ownerOneProject) ||
                    input.GetProperty("ownerProjectPath").GetString() == Path.GetFullPath(ownerTwoProject))
    .Select(input => input.GetProperty("ownerProjectPath").GetString()!).OrderBy(path => path, StringComparer.Ordinal).ToArray();
string[] localImportOwners = ownerAmbiguity.GetProperty("inputs").EnumerateArray()
    .Where(input => input.GetProperty("path").GetString() == Path.GetFullPath(ownerOneImport) ||
                    input.GetProperty("path").GetString() == Path.GetFullPath(ownerTwoImport))
    .Select(input => input.GetProperty("ownerProjectPath").GetString()!).OrderBy(path => path, StringComparer.Ordinal).ToArray();
string[] sharedFactOwners = ownerAmbiguity.GetProperty("facts").EnumerateArray()
    .Where(fact => fact.GetProperty("inputPath").GetString() == Path.GetFullPath(sharedOwnerImport) &&
                   fact.GetProperty("element").GetString() == "SharedOwnerMarker")
    .Where(fact => fact.GetProperty("ownerProjectPath").GetString() == Path.GetFullPath(ownerOneProject) ||
                   fact.GetProperty("ownerProjectPath").GetString() == Path.GetFullPath(ownerTwoProject))
    .Select(fact => fact.GetProperty("ownerProjectPath").GetString()!).OrderBy(path => path, StringComparer.Ordinal).ToArray();
string[] sharedEdgeOwners = ownerAmbiguity.GetProperty("unresolvedEdges").EnumerateArray()
    .Where(edge => edge.GetProperty("sourcePath").GetString() == Path.GetFullPath(sharedOwnerImport) &&
                   edge.GetProperty("expression").GetString() == "$(SharedUnknown)")
    .Select(edge => edge.GetProperty("ownerProjectPath").GetString()!).OrderBy(path => path, StringComparer.Ordinal).ToArray();
Check(ownerAmbiguityExit == 0 && ownerProjectRows.Length == 2 &&
      ownerProjectRows.Count(row => row.GetProperty("sha256").GetString() == ownerOneSha) == 2 && ownerOneSha == ownerTwoSha &&
      ownerAmbiguity.GetProperty("reviewStatus").GetString() == "Unreviewed" &&
      ownerAmbiguity.GetProperty("admissionStatus").GetString() == "NotAdmitted" &&
      ownerAmbiguity.GetProperty("inputs").EnumerateArray().Any(input =>
          input.GetProperty("path").GetString() == Path.GetFullPath(ownerOneProject) &&
          input.GetProperty("ownerProjectPath").GetString() == Path.GetFullPath(ownerOneProject) &&
          input.GetProperty("ownerProjectSha256").GetString() == ownerOneSha) &&
      sharedImportOwners.SequenceEqual([Path.GetFullPath(ownerOneProject), Path.GetFullPath(ownerTwoProject)], StringComparer.Ordinal) &&
      localImportOwners.SequenceEqual([Path.GetFullPath(ownerOneProject), Path.GetFullPath(ownerTwoProject)], StringComparer.Ordinal) &&
      sharedFactOwners.SequenceEqual([Path.GetFullPath(ownerOneProject), Path.GetFullPath(ownerTwoProject)], StringComparer.Ordinal) &&
      sharedEdgeOwners.SequenceEqual([Path.GetFullPath(ownerOneProject), Path.GetFullPath(ownerTwoProject)], StringComparer.Ordinal) &&
      ownerAmbiguity.GetProperty("unresolvedEdges").EnumerateArray().Where(edge =>
          edge.GetProperty("sourcePath").GetString() == Path.GetFullPath(sharedOwnerImport) &&
          edge.GetProperty("expression").GetString() == "$(SharedUnknown)").All(edge =>
          edge.GetProperty("ownerProjectSha256").GetString() == ownerOneSha),
    "import review must preserve input, fact, and edge ownership while SHA-pinning identical project bytes");
string repeatImportReviewOutput = Path.Combine(importedBuildRoot, "import-review-repeat.json");
int repeatImportReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", importedBuildProject,
    "--graph-root", importedBuildRoot, "--output", repeatImportReviewOutput]);
Check(repeatImportReviewExit == 0 &&
      (await File.ReadAllBytesAsync(repeatImportReviewOutput)).SequenceEqual(importReviewBytes),
    "static import-review report bytes must be reproducible across output destinations");
string adversarialReviewProject = Path.Combine(importedBuildRoot, "AdversarialReview.csproj");
string reviewExecutionMarker = Path.Combine(importedBuildRoot, "review-executed.marker");
await File.WriteAllTextAsync(adversarialReviewProject, $"""
    <Project Sdk="Microsoft.NET.Sdk">
      <Import Project="$(UntrustedImportPath)" Condition="'$(ReviewImports)' == 'true'" />
      <PropertyGroup Condition="'$(Configuration)' == 'Release'"><ReviewFlag>inactive-unless-evaluated</ReviewFlag></PropertyGroup>
      <ItemGroup><ProjectReference Include="$(UntrustedProjectReference)" /></ItemGroup>
      <Target Name="ReviewMustNotExecute" BeforeTargets="Build">
        <WriteLinesToFile File="{reviewExecutionMarker}" Lines="executed" Overwrite="true" />
      </Target>
    </Project>
    """);
string adversarialReviewOutput = Path.Combine(importedBuildRoot, "adversarial-import-review.json");
int adversarialReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", adversarialReviewProject,
    "--graph-root", importedBuildRoot, "--output", adversarialReviewOutput]);
using JsonDocument adversarialReviewDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(adversarialReviewOutput));
JsonElement adversarialReview = adversarialReviewDocument.RootElement;
Check(adversarialReviewExit == 0 && !File.Exists(reviewExecutionMarker) &&
      !adversarialReview.GetProperty("closureComplete").GetBoolean() &&
      !adversarialReview.GetProperty("evaluationInvoked").GetBoolean() &&
      !adversarialReview.GetProperty("captureProduced").GetBoolean() &&
      adversarialReview.GetProperty("unresolvedEdges").EnumerateArray().Any(edge =>
          (edge.GetProperty("expression").GetString() ?? "").Contains("$(Untrusted", StringComparison.Ordinal)) &&
      adversarialReview.GetProperty("facts").EnumerateArray().Any(fact => fact.GetProperty("element").GetString() == "Target") &&
      adversarialReview.GetProperty("facts").EnumerateArray().Any(fact => fact.GetProperty("element").GetString() == "WriteLinesToFile"),
    "static import review must report dynamic edges and task declarations as inert, unresolved facts without executing them");
string existingReviewOutput = Path.Combine(importedBuildRoot, "existing-review.json");
await File.WriteAllTextAsync(existingReviewOutput, "preserve-me");
int existingReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", importedBuildProject,
    "--graph-root", importedBuildRoot, "--output", existingReviewOutput]);
Check(existingReviewExit == 2 && await File.ReadAllTextAsync(existingReviewOutput) == "preserve-me",
    "static import review must refuse to overwrite an existing report");
string dtdReviewProject = Path.Combine(importedBuildRoot, "DtdReview.csproj");
await File.WriteAllTextAsync(dtdReviewProject, "<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><Project><PropertyGroup><Value>&x;</Value></PropertyGroup></Project>");
string dtdReviewOutput = Path.Combine(importedBuildRoot, "dtd-review.json");
int dtdReviewExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "review-imports", "--project", dtdReviewProject,
    "--graph-root", importedBuildRoot, "--output", dtdReviewOutput]);
Check(dtdReviewExit == 2 && !File.Exists(dtdReviewOutput),
    "static import review must reject DTD/entity input without emitting a partial review");
Directory.CreateDirectory(Path.Combine(importedBuildRoot, ".artifacts"));
await File.WriteAllTextAsync(Path.Combine(importedBuildRoot, ".artifacts", "hidden.cs"), "public static class HiddenSource { }");
string importedBuildOutput = Path.Combine(importedBuildRoot, "capture.json");
TextWriter importedBuildErrorOriginal = Console.Error;
using var importedBuildError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int importedBuildExit;
try
{
    Console.SetError(importedBuildError);
    importedBuildExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", importedBuildProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", importedBuildOutput, "--dotnet-root", dotnetRoot]);
}
finally
{
    Console.SetError(importedBuildErrorOriginal);
}
Check(importedBuildExit == 0 && File.Exists(importedBuildOutput),
    "exact approved Directory.Build imports must be evaluated in the isolated capture: " + importedBuildError);
if (importedBuildExit == 0)
{
    CSharpHlsProjectCaptureResultV1 importedCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
        await File.ReadAllBytesAsync(importedBuildOutput), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    Check(importedCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithBuildImports &&
          importedCapture.BuildImports is { Count: 2 } rows && rows.Select(row => row.Path).Order(StringComparer.Ordinal)
              .SequenceEqual(new[] { "Directory.Build.props", "Directory.Build.targets" }, StringComparer.Ordinal) &&
          rows.All(row => row.ProjectSha256 == importedCapture.ProjectSha256) &&
          importedCapture.Snapshot.Sources.Count == 1 && importedCapture.Snapshot.Sources[0].Path == "main.cs",
        "capture v3 must pin both approved import bytes to the owning project and omit .artifacts sources removed by targets");
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(importedCapture);
    CSharpHlsBuildImportCaptureV1[] importRows = importedCapture.BuildImports!.ToArray();
    CSharpHlsProjectCaptureResultV1[] invalidImportCaptures =
    [
        importedCapture with { BuildImports = [importRows[0] with { Sha256 = new string('0', 64) }, importRows[1]] },
        importedCapture with { BuildImports = [importRows[0] with { Base64 = Convert.ToBase64String("changed"u8.ToArray()) }, importRows[1]] },
        importedCapture with { BuildImports = [importRows[0] with { ProjectSha256 = new string('0', 64) }, importRows[1]] },
        importedCapture with { BuildImports = [importRows[0] with { Path = "../Directory.Build.props" }, importRows[1]] },
        importedCapture with { BuildImports = [importRows[0] with { Path = "Directory.Build.targets" }, importRows[1]] }
    ];
    foreach (CSharpHlsProjectCaptureResultV1 invalidImportCapture in invalidImportCaptures)
    {
        bool refused = false;
        try { CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(invalidImportCapture); }
        catch (InvalidDataException) { refused = true; }
        Check(refused, "capture buildImports must reject changed SHA/base64, unknown owner/path and duplicate rows");
    }
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(importedCapture with { BuildImports = null });
}
string approvedImportSha = Sha(await File.ReadAllBytesAsync(importedBuildProps));
await File.AppendAllTextAsync(importedBuildProps, "\n");
string changedImportSha = Sha(await File.ReadAllBytesAsync(importedBuildProps));
string changedImportOutput = Path.Combine(importedBuildRoot, "changed-capture.json");
TextWriter changedImportErrorOriginal = Console.Error;
using var changedImportError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int changedImportExit;
try
{
    Console.SetError(changedImportError);
    changedImportExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", importedBuildProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", changedImportOutput, "--dotnet-root", dotnetRoot]);
}
finally { Console.SetError(changedImportErrorOriginal); }
Check(changedImportExit == 2 && !File.Exists(changedImportOutput) &&
      changedImportError.ToString().Contains("exact approved content pin", StringComparison.Ordinal) &&
      changedImportError.ToString().Contains($"expectedSha256={approvedImportSha}, observedSha256={changedImportSha}.", StringComparison.Ordinal),
    "capture-project must refuse changed bytes and report the exact expected/observed Directory.Build import pins: " + changedImportError);
}
finally
{
    string fullImportRoot = Path.GetFullPath(importedBuildRoot);
    string fullTempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!fullImportRoot.StartsWith(fullTempRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
        !Path.GetFileName(fullImportRoot).StartsWith("cw-hls-approved-import-", StringComparison.Ordinal))
        throw new InvalidOperationException("Refusing to clean an import fixture outside its owned temporary directory.");
    if (Directory.Exists(fullImportRoot))
    {
        DirectoryInfo fixtureDirectory = new(fullImportRoot);
        if ((fixtureDirectory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Refusing to clean a reparse-point import fixture directory.");
        Directory.Delete(fullImportRoot, recursive: true);
    }
}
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
Check(projectCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType &&
      projectCapture.Status == "CapturedSdkEvaluatedCompileItems" && projectCapture.Coverage == "ProjectEvaluated" &&
      projectCapture.TargetFramework == "net11.0" && projectCapture.Configuration == "Debug" &&
      projectCapture.ProjectSha256 == Sha(await File.ReadAllBytesAsync(projectPath)) &&
      projectCapture.Snapshot.TargetFramework == projectCapture.TargetFramework &&
      projectCapture.SdkVersion == CSharpHlsRequestReaderV2.BuildSdkVersion &&
      projectCapture.Snapshot.LanguageVersion == "15.0" && projectCapture.Snapshot.OutputType == "Library" &&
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
    "<Compile Include=\"logic.cs\" />", "<Compile Include=\"**/*.cs\" />", StringComparison.Ordinal));
int globCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", globProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", Path.Combine(projectRoot, "glob-capture.json")]);
Check(globCaptureExit == 2 && !File.Exists(Path.Combine(projectRoot, "glob-capture.json")),
    "restricted SDK capture must refuse recursive Compile globs without writing a partial snapshot");
string boundedGlobRoot = Path.Combine(Path.GetTempPath(), "cw-hls-bounded-glob-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(boundedGlobRoot);
try
{
    Directory.CreateDirectory(Path.Combine(boundedGlobRoot, "SourceSnapshot", "nested"));
    Directory.CreateDirectory(Path.Combine(boundedGlobRoot, "CompilerFacts"));
    await File.WriteAllTextAsync(Path.Combine(boundedGlobRoot, "SourceSnapshot", "Alpha.cs"),
        "public static class Alpha { public static int Value => 1; }");
    await File.WriteAllTextAsync(Path.Combine(boundedGlobRoot, "SourceSnapshot", "nested", "Excluded.cs"),
        "public static class Excluded { }");
    await File.WriteAllTextAsync(Path.Combine(boundedGlobRoot, "CompilerFacts", "Beta.cs"),
        "public static class Beta { public static int Value => 2; }");
    string boundedGlobProject = Path.Combine(boundedGlobRoot, "BoundedGlob.csproj");
    await File.WriteAllTextAsync(boundedGlobProject, """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
            <DefineConstants>$(DefineConstants);HLS_GLOB;HLS_COMPANION</DefineConstants>
          </PropertyGroup>
          <ItemGroup>
            <Compile Include="SourceSnapshot/*.cs" />
            <Compile Include="CompilerFacts/*.cs" />
          </ItemGroup>
        </Project>
        """);
    string boundedGlobCapturePath = Path.Combine(boundedGlobRoot, "capture.json");
    int boundedGlobExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", boundedGlobProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", boundedGlobCapturePath, "--dotnet-root", dotnetRoot]);
    Check(boundedGlobExit == 0 && File.Exists(boundedGlobCapturePath),
        "safe one-level Compile globs and literal DefineConstants append must capture: " + boundedGlobCapturePath);
    CSharpHlsProjectCaptureResultV1 boundedGlobCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
        await File.ReadAllBytesAsync(boundedGlobCapturePath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    string[] boundedGlobSources = boundedGlobCapture.Snapshot.Sources.Where(source =>
            !source.Path.StartsWith(CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal))
        .Select(source => source.Path).Order(StringComparer.Ordinal).ToArray();
    Check(boundedGlobSources
              .SequenceEqual(new[] { "CompilerFacts/Beta.cs", "SourceSnapshot/Alpha.cs" }, StringComparer.Ordinal) &&
          boundedGlobCapture.Snapshot.Defines.Contains("HLS_GLOB") && boundedGlobCapture.Snapshot.Defines.Contains("HLS_COMPANION") &&
          boundedGlobCapture.Snapshot.Defines.Contains("DEBUG") && boundedGlobCapture.Snapshot.Defines.Contains("NET11_0"),
        "one-level glob expansion must exclude nested files and preserve each literal appended define");

    string changedGlobProject = Path.Combine(boundedGlobRoot, "ChangedDefine.csproj");
    await File.WriteAllTextAsync(changedGlobProject, (await File.ReadAllTextAsync(boundedGlobProject)).Replace(
        "$(DefineConstants);HLS_GLOB;HLS_COMPANION", "$(Configuration);HLS_GLOB", StringComparison.Ordinal));
    string changedDefineOutput = Path.Combine(boundedGlobRoot, "changed-define.json");
    TextWriter changedDefineErrorOriginal = Console.Error;
    using var changedDefineError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int changedDefineExit;
    try
    {
        Console.SetError(changedDefineError);
        changedDefineExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", changedGlobProject,
            "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
            "--output", changedDefineOutput, "--dotnet-root", dotnetRoot]);
    }
    finally { Console.SetError(changedDefineErrorOriginal); }
    Check(changedDefineExit == 2 && !File.Exists(changedDefineOutput) &&
          changedDefineError.ToString().Contains("Unsupported, conditional or duplicate project property: DefineConstants", StringComparison.Ordinal),
        "DefineConstants must refuse unrelated property expansion without writing a partial capture");
    foreach ((string label, string value) in new[]
    {
        ("invalid-identifier", "$(DefineConstants);HLS-BAD"),
        ("duplicate-identifier", "$(DefineConstants);HLS_DUP;HLS_DUP"),
        ("empty-append", "$(DefineConstants);")
    })
    {
        string invalidDefineProject = Path.Combine(boundedGlobRoot, "Invalid-Define-" + label + ".csproj");
        await File.WriteAllTextAsync(invalidDefineProject, (await File.ReadAllTextAsync(boundedGlobProject)).Replace(
            "$(DefineConstants);HLS_GLOB;HLS_COMPANION", value, StringComparison.Ordinal));
        string invalidDefineOutput = Path.Combine(boundedGlobRoot, "invalid-define-" + label + ".json");
        int invalidDefineExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", invalidDefineProject,
            "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
            "--output", invalidDefineOutput, "--dotnet-root", dotnetRoot]);
        Check(invalidDefineExit == 2 && !File.Exists(invalidDefineOutput),
            "DefineConstants append must reject invalid, duplicate and empty literal identifiers: " + label);
    }

    foreach ((string label, string pattern) in new[]
    {
        ("recursive", "SourceSnapshot/**/*.cs"),
        ("question", "SourceSnapshot/?*.cs"),
        ("escape", "../*.cs"),
        ("list", "SourceSnapshot/*.cs;CompilerFacts/*.cs")
    })
    {
        string invalidProject = Path.Combine(boundedGlobRoot, "Invalid-" + label + ".csproj");
        await File.WriteAllTextAsync(invalidProject, (await File.ReadAllTextAsync(boundedGlobProject)).Replace(
            "SourceSnapshot/*.cs", pattern, StringComparison.Ordinal));
        string invalidOutput = Path.Combine(boundedGlobRoot, "invalid-" + label + ".json");
        int invalidExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", invalidProject,
            "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
            "--output", invalidOutput, "--dotnet-root", dotnetRoot]);
        Check(invalidExit == 2 && !File.Exists(invalidOutput), "unsupported Compile glob form must refuse: " + label);
    }

    await File.WriteAllTextAsync(Path.Combine(boundedGlobRoot, "SourceSnapshot", "Gamma.cs"),
        "public static class Gamma { public static int Value => 3; }");
    string changedMembershipOutput = Path.Combine(boundedGlobRoot, "changed-membership.json");
    int changedMembershipExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", boundedGlobProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", changedMembershipOutput, "--dotnet-root", dotnetRoot]);
    Check(changedMembershipExit == 0 && File.Exists(changedMembershipOutput),
        "a later capture must observe changed membership in a bounded Compile glob");
    CSharpHlsProjectCaptureResultV1 changedMembership = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
        await File.ReadAllBytesAsync(changedMembershipOutput), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    CSharpHlsSnapshotFileV1[] changedGlobSources = changedMembership.Snapshot.Sources.Where(source =>
        !source.Path.StartsWith(CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal)).ToArray();
    Check(changedGlobSources.Length == 3 && changedGlobSources.Any(source => source.Path == "SourceSnapshot/Gamma.cs") &&
          changedGlobSources.All(source => source.Path != "SourceSnapshot/nested/Excluded.cs"),
        "bounded glob recapture must include new direct children while continuing to exclude nested files");
}
finally
{
    string fullGlobRoot = Path.GetFullPath(boundedGlobRoot);
    string fullTempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!fullGlobRoot.StartsWith(fullTempRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
        !Path.GetFileName(fullGlobRoot).StartsWith("cw-hls-bounded-glob-", StringComparison.Ordinal))
        throw new InvalidOperationException("Refusing to clean a glob fixture outside its owned temporary directory.");
    if (Directory.Exists(fullGlobRoot))
    {
        DirectoryInfo fixtureDirectory = new(fullGlobRoot);
        if ((fixtureDirectory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Refusing to clean a reparse-point glob fixture directory.");
        Directory.Delete(fullGlobRoot, recursive: true);
    }
}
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
string sdkRoslynProfileRoot = Path.Combine(Path.GetTempPath(), "cw-hls-sdk-roslyn-profile-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(sdkRoslynProfileRoot);
try
{
    string sdkRoslynProfileProject = Path.Combine(sdkRoslynProfileRoot, "RoslynProfile.csproj");
    string sdkRoslynProfileProjectText = (await File.ReadAllTextAsync(projectPath)).Replace("</Project>", """
      <ItemGroup><PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="5.12.0" Condition="'$(UseSdkRoslynForCompanion)' != 'true'" /></ItemGroup>
      <ItemGroup Condition="'$(UseSdkRoslynForCompanion)' == 'true'"><AssemblyMetadata Include="CompanionSdkRoslynHost" Value="$(NETCoreSdkVersion)" /></ItemGroup>
      <Import Project="SdkRoslynHost.targets" />
    </Project>
    """, StringComparison.Ordinal);
    await File.WriteAllTextAsync(sdkRoslynProfileProject, sdkRoslynProfileProjectText);
    foreach (string file in new[] { "logic.cs", "helper.cs", "other.cs", "rules.txt", "embedded.xml" })
        File.Copy(Path.Combine(projectRoot, file), Path.Combine(sdkRoslynProfileRoot, file));
    Directory.CreateDirectory(Path.Combine(sdkRoslynProfileRoot, "lib"));
    File.Copy(Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"),
        Path.Combine(sdkRoslynProfileRoot, "lib", "CircuitWeave.Contracts.dll"));
    string sdkRoslynTargetsFixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ApprovedSdkRoslyn", "SdkRoslynHost.targets");
    File.Copy(sdkRoslynTargetsFixture, Path.Combine(sdkRoslynProfileRoot, "SdkRoslynHost.targets"));

    string sdkRoslynPackageCache = Path.Combine(sdkRoslynProfileRoot, "package-cache");
    string sdkRoslynPackageFolder = Path.Combine(sdkRoslynPackageCache, "microsoft.codeanalysis.csharp", "5.12.0");
    Directory.CreateDirectory(sdkRoslynPackageFolder);
    string sdkRoslynPackageAssetPath = "lib/netstandard2.0/Microsoft.CodeAnalysis.CSharp.dll";
    byte[] sdkRoslynPackageDll = File.ReadAllBytes(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location);
    string sdkRoslynPackageArchivePath = Path.Combine(sdkRoslynPackageFolder, "microsoft.codeanalysis.csharp.5.12.0.nupkg");
    using (var packageStream = File.Create(sdkRoslynPackageArchivePath))
    using (var archive = new System.IO.Compression.ZipArchive(packageStream, System.IO.Compression.ZipArchiveMode.Create))
    using (var entry = archive.CreateEntry(sdkRoslynPackageAssetPath).Open())
        await entry.WriteAsync(sdkRoslynPackageDll);
    byte[] sdkRoslynPackageArchive = await File.ReadAllBytesAsync(sdkRoslynPackageArchivePath);
    string sdkRoslynPackageContentHash = Convert.ToBase64String(SHA512.HashData(sdkRoslynPackageArchive));
    await File.WriteAllTextAsync(sdkRoslynPackageArchivePath + ".sha512", sdkRoslynPackageContentHash);
    await File.WriteAllTextAsync(Path.Combine(sdkRoslynPackageFolder, ".nupkg.metadata"),
        JsonSerializer.Serialize(new { version = 2, contentHash = sdkRoslynPackageContentHash, source = "local-test" }));
    string sdkRoslynAssetsPath = Path.Combine(sdkRoslynProfileRoot, "obj", "project.assets.json");
    Directory.CreateDirectory(Path.GetDirectoryName(sdkRoslynAssetsPath)!);
    await File.WriteAllBytesAsync(sdkRoslynAssetsPath, JsonSerializer.SerializeToUtf8Bytes(new
    {
        version = 3,
        targets = new Dictionary<string, object>
        {
            ["net11.0"] = new Dictionary<string, object>
            {
                ["Microsoft.CodeAnalysis.CSharp/5.12.0"] = new
                {
                    type = "package",
                    compile = new Dictionary<string, object> { [sdkRoslynPackageAssetPath] = new { } }
                }
            }
        },
        libraries = new Dictionary<string, object>
        {
            ["Microsoft.CodeAnalysis.CSharp/5.12.0"] = new
            {
                type = "package", path = "microsoft.codeanalysis.csharp/5.12.0", sha512 = sdkRoslynPackageContentHash
            }
        },
        project = new
        {
            restore = new { projectPath = sdkRoslynProfileProject },
            frameworks = new Dictionary<string, object>
            {
                ["net11.0"] = new
                {
                    dependencies = new Dictionary<string, object>
                    {
                        ["Microsoft.CodeAnalysis.CSharp"] = new { target = "Package", version = "[5.12.0, )" }
                    }
                }
            }
        },
        packageFolders = new Dictionary<string, object>
        {
            [sdkRoslynPackageCache + Path.DirectorySeparatorChar] = new { }
        }
    }));
    byte[] sdkRoslynAssetsBaseline = await File.ReadAllBytesAsync(sdkRoslynAssetsPath);
    string sdkRoslynProfileCapturePath = Path.Combine(sdkRoslynProfileRoot, "capture-v5.json");
    int sdkRoslynProfileExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkRoslynProfileProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", sdkRoslynProfileCapturePath]);
    Check(sdkRoslynProfileExit == 0 && File.Exists(sdkRoslynProfileCapturePath),
        "exact Roslyn package condition, inactive metadata group and pinned target import must evaluate with UseSdkRoslynForCompanion=false");
    CSharpHlsProjectCaptureResultV1 sdkRoslynProfileCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
        await File.ReadAllBytesAsync(sdkRoslynProfileCapturePath), captureReadOptions)!;
    byte[] sdkRoslynImportedTargetBytes = await File.ReadAllBytesAsync(Path.Combine(sdkRoslynProfileRoot, "SdkRoslynHost.targets"));
    CSharpHlsBuildImportCaptureV1 sdkRoslynImport = sdkRoslynProfileCapture.BuildImports!.Single(row => row.Path == "SdkRoslynHost.targets");
Check(sdkRoslynProfileCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType &&
          sdkRoslynProfileCapture.Snapshot.LanguageVersion == "15.0" &&
          sdkRoslynProfileCapture.Snapshot.OutputType == "Library" &&
          sdkRoslynProfileCapture.GraphRoot == sdkRoslynProfileRoot && sdkRoslynProfileCapture.UseSdkRoslynForCompanion == false &&
          sdkRoslynImport.ProjectSha256 == sdkRoslynProfileCapture.ProjectSha256 &&
          sdkRoslynImport.Sha256 == "dfcb7a2a9d2411eb5c8091133c1e2fd555a1e6c880ea0650332afef500b2e8b2" &&
          Convert.FromBase64String(sdkRoslynImport.Base64).SequenceEqual(sdkRoslynImportedTargetBytes),
        "capture v7 must bind effective LangVersion/outputType, fixed false profile and exact imported target bytes to the owner project");
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(sdkRoslynProfileCapture);
    string sdkRoslynGraphRoot = Path.Combine(sdkRoslynProfileRoot, "Graph");
    string sdkRoslynGraphHardwareBridge = Path.Combine(sdkRoslynGraphRoot, "HardwareBridge");
    string sdkRoslynGraphNodeRoot = Path.Combine(sdkRoslynGraphRoot, "Roslyn");
    Directory.CreateDirectory(sdkRoslynGraphHardwareBridge);
    Directory.CreateDirectory(sdkRoslynGraphNodeRoot);
    foreach (string file in new[] { "logic.cs", "helper.cs", "other.cs", "rules.txt", "embedded.xml" })
    {
        File.Copy(Path.Combine(projectRoot, file), Path.Combine(sdkRoslynGraphHardwareBridge, file));
        File.Copy(Path.Combine(projectRoot, file), Path.Combine(sdkRoslynGraphNodeRoot, file));
    }
    foreach (string ownerRoot in new[] { sdkRoslynGraphHardwareBridge, sdkRoslynGraphNodeRoot })
    {
        Directory.CreateDirectory(Path.Combine(ownerRoot, "lib"));
        File.Copy(Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"),
            Path.Combine(ownerRoot, "lib", "CircuitWeave.Contracts.dll"));
    }
    File.Copy(sdkRoslynTargetsFixture, Path.Combine(sdkRoslynGraphNodeRoot, "SdkRoslynHost.targets"));
    string sdkRoslynGraphNodeProject = Path.Combine(sdkRoslynGraphNodeRoot, "RoslynProfile.csproj");
    await File.WriteAllTextAsync(sdkRoslynGraphNodeProject, sdkRoslynProfileProjectText.Replace(
        "<AssemblyName>HlsSmoke</AssemblyName>", "<AssemblyName>RoslynProfile</AssemblyName>", StringComparison.Ordinal));
    JsonNode sdkRoslynGraphAssets = JsonNode.Parse(await File.ReadAllBytesAsync(sdkRoslynAssetsPath))!;
    sdkRoslynGraphAssets["project"]!["restore"]!["projectPath"] = sdkRoslynGraphNodeProject;
    string sdkRoslynGraphAssetsPath = Path.Combine(sdkRoslynGraphNodeRoot, "obj", "project.assets.json");
    Directory.CreateDirectory(Path.GetDirectoryName(sdkRoslynGraphAssetsPath)!);
    await File.WriteAllBytesAsync(sdkRoslynGraphAssetsPath, JsonSerializer.SerializeToUtf8Bytes(sdkRoslynGraphAssets));
    string sdkRoslynGraphRootProject = Path.Combine(sdkRoslynGraphHardwareBridge, "HardwareBridge.csproj");
    string sdkRoslynGraphRootProjectText = (await File.ReadAllTextAsync(projectPath)).Replace("</Project>", """
      <ItemGroup><ProjectReference Include="../Roslyn/RoslynProfile.csproj" /></ItemGroup>
    </Project>
    """, StringComparison.Ordinal);
    await File.WriteAllTextAsync(sdkRoslynGraphRootProject, sdkRoslynGraphRootProjectText);
    string sdkRoslynGraphCapturePath = Path.Combine(sdkRoslynGraphRoot, "capture-v5-graph.json");
    int sdkRoslynGraphExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkRoslynGraphRootProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--graph-root", sdkRoslynGraphRoot, "--output", sdkRoslynGraphCapturePath]);
    Check(sdkRoslynGraphExit == 0 && File.Exists(sdkRoslynGraphCapturePath),
        "capture v5 must propagate its false global property and child-owned imports through an explicit ProjectReference graph");
    CSharpHlsProjectCaptureResultV1 sdkRoslynGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
        await File.ReadAllBytesAsync(sdkRoslynGraphCapturePath), captureReadOptions)!;
    CSharpHlsProjectNodeSnapshotV1 sdkRoslynGraphNode = sdkRoslynGraphCapture.Snapshot.ProjectReferences!.Single();
    CSharpHlsBuildImportCaptureV1 sdkRoslynGraphImport = sdkRoslynGraphCapture.BuildImports!.Single(row => row.Path == "SdkRoslynHost.targets");
    Check(sdkRoslynGraphCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata &&
          sdkRoslynGraphCapture.Snapshot.LanguageVersion == "15.0" && sdkRoslynGraphNode.LanguageVersion == "15.0" &&
          sdkRoslynGraphCapture.Snapshot.OutputType == "Library" && sdkRoslynGraphNode.OutputType == "Library" &&
          sdkRoslynGraphCapture.GraphRoot == sdkRoslynGraphRoot && sdkRoslynGraphCapture.UseSdkRoslynForCompanion == false &&
          sdkRoslynGraphNode.SourceRoot == sdkRoslynGraphNodeRoot && sdkRoslynGraphImport.ProjectSha256 == sdkRoslynGraphNode.ProjectSha256 &&
          sdkRoslynGraphImport.ProjectSha256 != sdkRoslynGraphCapture.ProjectSha256 &&
          sdkRoslynGraphImport.Sha256 == "dfcb7a2a9d2411eb5c8091133c1e2fd555a1e6c880ea0650332afef500b2e8b2",
        "capture v5 must bind the Roslyn import to the child project SHA, not the HardwareBridge root project");
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(sdkRoslynGraphCapture);
    JsonNode staleSdkRoslynAssets = JsonNode.Parse(sdkRoslynAssetsBaseline)!;
    staleSdkRoslynAssets["project"]!["frameworks"]!["net11.0"]!["dependencies"]!["Microsoft.CodeAnalysis.CSharp"]!["version"] = "[5.11.0, )";
    await File.WriteAllBytesAsync(sdkRoslynAssetsPath, JsonSerializer.SerializeToUtf8Bytes(staleSdkRoslynAssets));
    string staleSdkRoslynCapture = Path.Combine(sdkRoslynProfileRoot, "stale-assets.json");
    int staleSdkRoslynExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkRoslynProfileProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", staleSdkRoslynCapture]);
    Check(staleSdkRoslynExit == 2 && !File.Exists(staleSdkRoslynCapture),
        "capture v5 must refuse restored assets whose exact PackageReference version differs");
    await File.WriteAllBytesAsync(sdkRoslynAssetsPath, sdkRoslynAssetsBaseline);
    CSharpHlsProjectCaptureResultV1[] invalidV5Captures =
    [
        sdkRoslynProfileCapture with { UseSdkRoslynForCompanion = true },
        sdkRoslynProfileCapture with { BuildImports = sdkRoslynProfileCapture.BuildImports!.Select(row => row.Path == "SdkRoslynHost.targets" ? row with { Sha256 = new string('0', 64) } : row).ToArray() },
        sdkRoslynProfileCapture with { BuildImports = sdkRoslynProfileCapture.BuildImports!.Select(row => row.Path == "SdkRoslynHost.targets" ? row with { Path = "../SdkRoslynHost.targets" } : row).ToArray() }
    ];
    foreach (CSharpHlsProjectCaptureResultV1 invalidCapture in invalidV5Captures)
    {
        bool refused = false;
        try { CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(invalidCapture); }
        catch (InvalidDataException) { refused = true; }
        Check(refused, "capture v5 must refuse a changed profile marker or tampered imported-target path/SHA");
    }
    string wrongPackageConditionCapture = Path.Combine(sdkRoslynProfileRoot, "wrong-package-condition.json");
    string wrongPackageConditionProject = Path.Combine(sdkRoslynProfileRoot, "WrongPackageCondition.csproj");
    await File.WriteAllTextAsync(wrongPackageConditionProject, sdkRoslynProfileProjectText.Replace(
        "'$(UseSdkRoslynForCompanion)' != 'true'", "'$(UseSdkRoslynForCompanion)' == 'false'", StringComparison.Ordinal));
    int wrongPackageConditionExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", wrongPackageConditionProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", wrongPackageConditionCapture]);
    Check(wrongPackageConditionExit == 2 && !File.Exists(wrongPackageConditionCapture),
        "capture v5 must reject a semantically similar but non-exact PackageReference condition");
    string wrongMetadataConditionProject = Path.Combine(sdkRoslynProfileRoot, "WrongMetadataCondition.csproj");
    await File.WriteAllTextAsync(wrongMetadataConditionProject, sdkRoslynProfileProjectText.Replace(
        "'$(UseSdkRoslynForCompanion)' == 'true'", "'$(UseSdkRoslynForCompanion)' == 'false'", StringComparison.Ordinal));
    string wrongMetadataConditionCapture = Path.Combine(sdkRoslynProfileRoot, "wrong-metadata-condition.json");
    int wrongMetadataConditionExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", wrongMetadataConditionProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", wrongMetadataConditionCapture]);
    Check(wrongMetadataConditionExit == 2 && !File.Exists(wrongMetadataConditionCapture),
        "capture v5 must reject a non-exact complementary inactive AssemblyMetadata condition");
    string wrongImportProject = Path.Combine(sdkRoslynProfileRoot, "WrongImport.csproj");
    await File.WriteAllTextAsync(wrongImportProject, sdkRoslynProfileProjectText.Replace(
        "<Import Project=\"SdkRoslynHost.targets\" />", "<Import Project=\"../SdkRoslynHost.targets\" />", StringComparison.Ordinal));
    string wrongImportCapture = Path.Combine(sdkRoslynProfileRoot, "wrong-import.json");
    int wrongImportExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", wrongImportProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", wrongImportCapture]);
    Check(wrongImportExit == 2 && !File.Exists(wrongImportCapture),
        "capture v5 must reject import path changes outside the exact local SdkRoslynHost.targets path");
    await File.AppendAllTextAsync(Path.Combine(sdkRoslynProfileRoot, "SdkRoslynHost.targets"), "<!-- changed -->");
    string changedImportCapture = Path.Combine(sdkRoslynProfileRoot, "changed-import.json");
    StringWriter changedImportStderr = new();
    TextWriter originalStderr = Console.Error;
    int changedImportExit;
    try
    {
        Console.SetError(changedImportStderr);
        changedImportExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", sdkRoslynProfileProject,
            "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
            "--output", changedImportCapture]);
    }
    finally { Console.SetError(originalStderr); }
    byte[] changedImportBytes = await File.ReadAllBytesAsync(Path.Combine(sdkRoslynProfileRoot, "SdkRoslynHost.targets"));
    string changedImportObservedSha = Convert.ToHexString(SHA256.HashData(changedImportBytes)).ToLowerInvariant();
    using JsonDocument changedImportError = JsonDocument.Parse(changedImportStderr.ToString());
    string changedImportMessage = changedImportError.RootElement.GetProperty("message").GetString()!;
    Check(changedImportExit == 2 && !File.Exists(changedImportCapture) &&
          changedImportMessage.Contains("expectedSha256=" + sdkRoslynImport.Sha256, StringComparison.Ordinal) &&
          changedImportMessage.Contains("observedSha256=" + changedImportObservedSha, StringComparison.Ordinal),
        "capture must refuse changed approved import bytes without output and report the expected and observed SHA-256 pins");
}
finally
{
    string fullProfileRoot = Path.GetFullPath(sdkRoslynProfileRoot);
    string fullTempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    if (!fullProfileRoot.StartsWith(fullTempRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
        !Path.GetFileName(fullProfileRoot).StartsWith("cw-hls-sdk-roslyn-profile-", StringComparison.Ordinal))
        throw new InvalidOperationException("Refusing to clean a Roslyn profile fixture outside its owned temporary directory.");
    if (Directory.Exists(fullProfileRoot)) Directory.Delete(fullProfileRoot, recursive: true);
}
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
    .Replace("<Compile Include=\"helper.cs\" />", "", StringComparison.Ordinal)
    .Replace("<Compile Include=\"other.cs\" />", "", StringComparison.Ordinal)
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
        "--graph-root", projectRoot, "--output", projectGraphCapturePath]);
}
finally { Console.SetError(projectGraphErrorOriginal); }
Check(projectGraphExit == 0 && File.Exists(projectGraphCapturePath) &&
      projectGraphError.ToString().Length == 0,
    "bounded SDK capture must recursively capture same-TFM ProjectReference compilation nodes: " + projectGraphError);
CSharpHlsProjectCaptureResultV1 projectGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(projectGraphCapturePath), captureReadOptions)!;
Check(projectGraphCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata &&
      projectGraphCapture.Snapshot.ProjectReferences!.Single().GlobalPropertiesToRemove is { Count: 0 },
    "same-TFM ProjectReference capture v9 must preserve an explicit canonical empty incoming edge-removal list");
string nonEmptyEdgeProjectPath = Path.Combine(projectRoot, "ProjectGraphNonEmptyEdge.csproj");
await File.WriteAllTextAsync(nonEmptyEdgeProjectPath, graphRootProjectText.Replace(
    "<ProjectReference Include=\"child/Child.csproj\" />",
    "<ProjectReference Include=\"child/Child.csproj\" GlobalPropertiesToRemove=\"OutputPath;DefineTestSupport\" />",
    StringComparison.Ordinal));
string nonEmptyEdgeCapturePath = Path.Combine(projectRoot, "non-empty-edge-capture.json");
int nonEmptyEdgeExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", nonEmptyEdgeProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--graph-root", projectRoot, "--output", nonEmptyEdgeCapturePath]);
Check(nonEmptyEdgeExit == 0 && File.Exists(nonEmptyEdgeCapturePath),
    "capture v9 must retain supported literal edge removals while Core reinitializes private output-isolation paths");
CSharpHlsProjectCaptureResultV1 nonEmptyEdgeCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(nonEmptyEdgeCapturePath), captureReadOptions)!;
CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(nonEmptyEdgeCapture);
Check(nonEmptyEdgeCapture.Snapshot.ProjectReferences!.Single().GlobalPropertiesToRemove!
          .SequenceEqual(new[] { "DefineTestSupport", "OutputPath" }, StringComparer.Ordinal),
    "capture v9 must canonically sort non-empty incoming edge metadata without dropping it");
string additionalPropertyProjectPath = Path.Combine(projectRoot, "ProjectGraphAdditionalProperty.csproj");
await File.WriteAllTextAsync(additionalPropertyProjectPath, graphRootProjectText.Replace(
    "<ProjectReference Include=\"child/Child.csproj\" />",
    "<ProjectReference Include=\"child/Child.csproj\" AdditionalProperties=\"LangVersion=13.0;Nullable=enable\" />",
    StringComparison.Ordinal));
string additionalPropertyCapturePath = Path.Combine(projectRoot, "additional-property-capture.json");
int additionalPropertyExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", additionalPropertyProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--graph-root", projectRoot, "--output", additionalPropertyCapturePath]);
Check(additionalPropertyExit == 0 && File.Exists(additionalPropertyCapturePath),
    "capture v11 must apply typed incoming ProjectReference global properties");
CSharpHlsProjectCaptureResultV1 additionalPropertyCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(additionalPropertyCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 additionalPropertyChild = additionalPropertyCapture.Snapshot.ProjectReferences!.Single();
Check(additionalPropertyCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties &&
      additionalPropertyChild.GlobalPropertiesToAdd is
          [{ Name: "LangVersion", Value: "13.0" }, { Name: "Nullable", Value: "enable" }] &&
      additionalPropertyChild.LanguageVersion == "13.0" && additionalPropertyChild.NullableMode == "enable",
    "capture v11 must bind edge additions to the child's evaluated compiler profile");
string defineConstantsEdgeProjectPath = Path.Combine(projectRoot, "ProjectGraphDefineConstantsEdge.csproj");
await File.WriteAllTextAsync(defineConstantsEdgeProjectPath, graphRootProjectText.Replace(
    "<ProjectReference Include=\"child/Child.csproj\" />",
    "<ProjectReference Include=\"child/Child.csproj\" AdditionalProperties=\"DefineConstants=EDGE_A%3BEDGE_B;Nullable=enable\" />",
    StringComparison.Ordinal));
string defineConstantsEdgeCapturePath = Path.Combine(projectRoot, "define-constants-edge-capture.json");
int defineConstantsEdgeExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", defineConstantsEdgeProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--graph-root", projectRoot, "--output", defineConstantsEdgeCapturePath]);
Check(defineConstantsEdgeExit == 0 && File.Exists(defineConstantsEdgeCapturePath),
    "capture v11 must decode literal escaped DefineConstants separators on a ProjectReference edge");
CSharpHlsProjectCaptureResultV1 defineConstantsEdgeCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(defineConstantsEdgeCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 defineConstantsEdgeChild = defineConstantsEdgeCapture.Snapshot.ProjectReferences!.Single();
Check(defineConstantsEdgeChild.GlobalPropertiesToAdd is
          [{ Name: "DefineConstants", Value: "EDGE_A;EDGE_B" }, { Name: "Nullable", Value: "enable" }] &&
      defineConstantsEdgeChild.Defines.Contains("EDGE_A", StringComparer.Ordinal) &&
      defineConstantsEdgeChild.Defines.Contains("EDGE_B", StringComparer.Ordinal) &&
      defineConstantsEdgeChild.NullableMode == "enable",
    "capture v11 must preserve the ordered edge define list in the child's evaluated compilation context");
foreach ((string Label, string Metadata) invalidDefineEdge in new[]
         {
             ("invalid-identifier", "DefineConstants=EDGE-BAD"),
             ("duplicate-symbol", "DefineConstants=EDGE_A%3BEDGE_A"),
             ("unsorted-symbols", "DefineConstants=EDGE_B%3BEDGE_A"),
             ("unsupported-escape", "DefineConstants=EDGE_A%3bEDGE_B")
         })
{
    string invalidProjectPath = Path.Combine(projectRoot, $"ProjectGraphDefineConstantsEdge-{invalidDefineEdge.Label}.csproj");
    await File.WriteAllTextAsync(invalidProjectPath, graphRootProjectText.Replace(
        "<ProjectReference Include=\"child/Child.csproj\" />",
        $"<ProjectReference Include=\"child/Child.csproj\" AdditionalProperties=\"{invalidDefineEdge.Metadata}\" />",
        StringComparison.Ordinal));
    int invalidExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", invalidProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--graph-root", projectRoot, "--output", Path.Combine(projectRoot, $"invalid-define-{invalidDefineEdge.Label}.json")]);
    Check(invalidExit == 2, $"ProjectReference DefineConstants must refuse {invalidDefineEdge.Label}");
}
string dynamicAdditionalPropertyProjectPath = Path.Combine(projectRoot, "ProjectGraphDynamicAdditionalProperty.csproj");
await File.WriteAllTextAsync(dynamicAdditionalPropertyProjectPath, graphRootProjectText.Replace(
    "<ProjectReference Include=\"child/Child.csproj\" />",
    "<ProjectReference Include=\"child/Child.csproj\" AdditionalProperties=\"LangVersion=$(LangVersion)\" />",
    StringComparison.Ordinal));
int dynamicAdditionalPropertyExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", dynamicAdditionalPropertyProjectPath,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--graph-root", projectRoot, "--output", Path.Combine(projectRoot, "dynamic-additional-property-capture.json")]);
Check(dynamicAdditionalPropertyExit == 2,
    "capture must refuse dynamic ProjectReference AdditionalProperties without emitting a capture");
string mixedChildDirectory = Path.Combine(projectRoot, "mixed-child");
Directory.CreateDirectory(mixedChildDirectory);
Directory.CreateDirectory(Path.Combine(mixedChildDirectory, "lib"));
File.Copy(Path.Combine(childProjectDirectory, "Helper.cs"), Path.Combine(mixedChildDirectory, "Helper.cs"));
File.Copy(Path.Combine(childProjectDirectory, "lib", "CircuitWeave.Contracts.dll"),
    Path.Combine(mixedChildDirectory, "lib", "CircuitWeave.Contracts.dll"));
string mixedChildProjectPath = Path.Combine(mixedChildDirectory, "Child.csproj");
string mixedChildProjectText = await File.ReadAllTextAsync(Path.Combine(childProjectDirectory, "Child.csproj"));
if (Directory.Exists(referencePack10))
{
await File.WriteAllTextAsync(mixedChildProjectPath, mixedChildProjectText.Replace("<TargetFramework>net11.0</TargetFramework>",
    "<TargetFramework>net10.0</TargetFramework>", StringComparison.Ordinal));
string mixedGraphProjectPath = Path.Combine(projectRoot, "ProjectGraphMixedTfm.csproj");
await File.WriteAllTextAsync(mixedGraphProjectPath, graphRootProjectText.Replace("child/Child.csproj",
    "mixed-child/Child.csproj", StringComparison.Ordinal));
string mixedGraphCapturePath = Path.Combine(projectRoot, "mixed-tfm-capture.json");
TextWriter mixedGraphErrorOriginal = Console.Error;
using var mixedGraphError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int mixedGraphExit;
try
{
    Console.SetError(mixedGraphError);
    mixedGraphExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", mixedGraphProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--graph-root", projectRoot, "--output", mixedGraphCapturePath]);
}
finally { Console.SetError(mixedGraphErrorOriginal); }
Check(mixedGraphExit == 0 && File.Exists(mixedGraphCapturePath) && mixedGraphError.ToString().Length == 0,
    "single-target mixed-TFM ProjectReference graph must capture against each node's pinned framework pack: " + mixedGraphError);
CSharpHlsProjectCaptureResultV1 mixedGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(mixedGraphCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 mixedChildNode = mixedGraphCapture.Snapshot.ProjectReferences!.Single();
Check(mixedGraphCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata &&
      mixedGraphCapture.Snapshot.TargetFramework == "net11.0" && mixedChildNode.TargetFramework == "net10.0" &&
      mixedChildNode.MetadataReferences.Any(reference => reference.Path.StartsWith("refs/net10.0/", StringComparison.Ordinal)),
    "capture v9 must retain distinct root/child TFMs and the child's matching pinned reference-pack lineage");
}
else
{
    Console.WriteLine("EvidenceUnavailable mixed-TFM net10.0 child capture requires absent pinned pack 10.0.15; case=NotRun.");
}
await File.WriteAllTextAsync(mixedChildProjectPath, mixedChildProjectText.Replace("<TargetFramework>net11.0</TargetFramework>",
    "<TargetFramework>netstandard2.0</TargetFramework>", StringComparison.Ordinal));
string netstandardGraphRoot = Path.Combine(projectRoot, "netstandard-profile-graph");
string netstandardGraphChildDirectory = Path.Combine(netstandardGraphRoot, "child");
Directory.CreateDirectory(netstandardGraphChildDirectory);
string netstandardGraphProjectPath = Path.Combine(netstandardGraphRoot, "Root.csproj");
string netstandardGraphChildProjectPath = Path.Combine(netstandardGraphChildDirectory, "Child.csproj");
await File.WriteAllTextAsync(Path.Combine(netstandardGraphRoot, "GraphRoot.cs"), graphRootSourceText);
await File.WriteAllTextAsync(netstandardGraphChildProjectPath, """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>netstandard2.0</TargetFramework><LangVersion>15.0</LangVersion>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems><ImplicitUsings>disable</ImplicitUsings>
        <Nullable>disable</Nullable><OutputType>Library</OutputType><GenerateAssemblyInfo>false</GenerateAssemblyInfo>
        <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute><AllowUnsafeBlocks>false</AllowUnsafeBlocks>
        <AssemblyName>HlsNetStandardChild</AssemblyName><DefineConstants>HLS_CHILD</DefineConstants>
      </PropertyGroup>
      <ItemGroup><Compile Include="Child.cs" /></ItemGroup>
    </Project>
    """);
await File.WriteAllTextAsync(Path.Combine(netstandardGraphChildDirectory, "Child.cs"),
    "namespace HlsChild { public static class Helper { public static uint Add(uint a, uint b) => unchecked(a + b); } }");
await File.WriteAllTextAsync(netstandardGraphProjectPath, """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net11.0</TargetFramework><LangVersion>15.0</LangVersion>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems><ImplicitUsings>disable</ImplicitUsings>
        <Nullable>disable</Nullable><OutputType>Library</OutputType><GenerateAssemblyInfo>false</GenerateAssemblyInfo>
        <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute><AllowUnsafeBlocks>false</AllowUnsafeBlocks>
        <AssemblyName>GraphRoot</AssemblyName><DefineConstants>HLS_SMOKE</DefineConstants>
      </PropertyGroup>
      <ItemGroup><Compile Include="GraphRoot.cs" /><ProjectReference Include="child/Child.csproj" /></ItemGroup>
    </Project>
    """);
var netstandardRestore = await RestoreProjectAsync(netstandardGraphProjectPath);
Check(netstandardRestore.ExitCode == 0,
    "netstandard2.0 graph fixture must restore its exact package/assets before capture: " +
    netstandardRestore.Output + netstandardRestore.Error);
string netstandardGraphCapturePath = Path.Combine(projectRoot, "netstandard-child-capture.json");
TextWriter netstandardGraphErrorOriginal = Console.Error;
using var netstandardGraphError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int netstandardGraphExit;
try
{
    Console.SetError(netstandardGraphError);
    netstandardGraphExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", netstandardGraphProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--graph-root", projectRoot, "--output", netstandardGraphCapturePath]);
}
finally { Console.SetError(netstandardGraphErrorOriginal); }
Check(netstandardGraphExit == 0 && File.Exists(netstandardGraphCapturePath) && netstandardGraphError.ToString().Length == 0,
    "capture v10 must bind an exact restored netstandard2.0 reference closure: " + netstandardGraphError);
CSharpHlsProjectCaptureResultV1 netstandardGraphCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(netstandardGraphCapturePath), captureReadOptions)!;
CSharpHlsProjectNodeSnapshotV1 netstandardChildNode = netstandardGraphCapture.Snapshot.ProjectReferences!.Single();
Check(netstandardGraphCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile &&
      netstandardChildNode.TargetFramework == "netstandard2.0" &&
      netstandardChildNode.FrameworkReferenceProfile is { ReferenceCount: 113, ReferenceBytes: 3_803_656 } profile &&
      profile.ReferenceClosureSha256 == CSharpHlsFrameworkReferenceProfileCodecV1.ReferenceClosureSha256 &&
      netstandardChildNode.MetadataReferences.Count(reference => reference.Path.StartsWith(
          CSharpHlsFrameworkReferenceProfileCodecV1.ReferencePrefix, StringComparison.Ordinal)) == 113,
    "capture v10 must carry the exact 113-reference netstandard closure and canonical profile digest");
Type referencePathEvaluatorType = typeof(CSharpHlsProjectCaptureV1).Assembly.GetType(
    "CircuitWeave.Cli.CSharpHlsMsBuildEvaluatorV1", throwOnError: true)!;
MethodInfo referencePathMetadataValidator = referencePathEvaluatorType.GetMethod(
    "ValidateReferencePathMetadata", BindingFlags.Static | BindingFlags.NonPublic)!;
bool ReferencePathMetadataAccepted(string json)
{
    using JsonDocument metadata = JsonDocument.Parse(json);
    try
    {
        referencePathMetadataValidator.Invoke(null, [metadata.RootElement]);
        return true;
    }
    catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException)
    {
        return false;
    }
}
Check(ReferencePathMetadataAccepted("{}") &&
      ReferencePathMetadataAccepted("{\"Aliases\":\"global\",\"EmbedInteropTypes\":\"false\"}") &&
      !ReferencePathMetadataAccepted("{\"Aliases\":\"hardware\"}") &&
      !ReferencePathMetadataAccepted("{\"EmbedInteropTypes\":\"true\"}"),
    "netstandard ReferencePath metadata must preserve default Roslyn alias/interop semantics and refuse deviations");
CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(netstandardGraphCapture);
bool rejectedNetStandardV9 = false;
try
{
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(netstandardGraphCapture with
    {
        SchemaVersion = CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata,
        Snapshot = netstandardGraphCapture.Snapshot with
        {
            ProjectReferences = [netstandardChildNode with { FrameworkReferenceProfile = null }]
        }
    });
}
catch (InvalidDataException) { rejectedNetStandardV9 = true; }
Check(rejectedNetStandardV9, "capture v9 must reject a netstandard node without its v10 framework profile");
bool rejectedNetStandardMissingReference = false;
try
{
    CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(netstandardGraphCapture with
    {
        Snapshot = netstandardGraphCapture.Snapshot with
        {
            ProjectReferences = [netstandardChildNode with
            {
                MetadataReferences = netstandardChildNode.MetadataReferences.Skip(1).ToArray()
            }]
        }
    });
}
catch (InvalidDataException) { rejectedNetStandardMissingReference = true; }
Check(rejectedNetStandardMissingReference, "capture v10 must reject a missing selected framework reference");
string forbiddenEdgeProjectPath = Path.Combine(projectRoot, "ProjectGraphRemoveTfm.csproj");
await File.WriteAllTextAsync(forbiddenEdgeProjectPath, graphRootProjectText.Replace(
    "<ProjectReference Include=\"child/Child.csproj\" />",
    "<ProjectReference Include=\"child/Child.csproj\" GlobalPropertiesToRemove=\"TargetFramework\" />",
    StringComparison.Ordinal));
string forbiddenEdgeCapturePath = Path.Combine(projectRoot, "forbidden-edge-capture.json");
TextWriter forbiddenEdgeErrorOriginal = Console.Error;
using var forbiddenEdgeError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int forbiddenEdgeExit;
try
{
    Console.SetError(forbiddenEdgeError);
    forbiddenEdgeExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", forbiddenEdgeProjectPath,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--graph-root", projectRoot, "--output", forbiddenEdgeCapturePath]);
}
finally { Console.SetError(forbiddenEdgeErrorOriginal); }
Check(forbiddenEdgeExit == 2 && !File.Exists(forbiddenEdgeCapturePath) &&
      forbiddenEdgeError.ToString().Contains("cannot remove a Core-selected TFM", StringComparison.Ordinal),
    "capture v9 must refuse an edge that removes the selected TFM input");
CSharpHlsProjectNodeSnapshotV1 childGraphNode = projectGraphCapture.Snapshot.ProjectReferences!.Single();
Check(childGraphNode.AssemblyName == "HlsChild" && childGraphNode.TargetFramework == "net11.0" &&
      childGraphNode.Configuration == "Debug" && childGraphNode.Sources.Single().Path == "Helper.cs" &&
      childGraphNode.Sources.Single().Sha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Helper.cs"))) &&
      childGraphNode.ProjectSha256 == Sha(await File.ReadAllBytesAsync(Path.Combine(childProjectDirectory, "Child.csproj"))),
    "ProjectReference node must bind child project, TFM/configuration and exact source bytes");
string boundedGraphWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-graph-boundary-" + Guid.NewGuid().ToString("N"));
string boundedGraphHardwareBridge = Path.Combine(boundedGraphWorkspace, "HardwareBridge");
string boundedGraphRoslyn = Path.Combine(boundedGraphWorkspace, "Roslyn");
Directory.CreateDirectory(boundedGraphHardwareBridge);
Directory.CreateDirectory(Path.Combine(boundedGraphRoslyn, "lib"));
Directory.CreateDirectory(Path.Combine(boundedGraphHardwareBridge, "lib"));
File.Copy(Path.Combine(projectRoot, "GraphRoot.cs"), Path.Combine(boundedGraphHardwareBridge, "GraphRoot.cs"));
File.Copy(Path.Combine(projectRoot, "lib", "CircuitWeave.Contracts.dll"),
    Path.Combine(boundedGraphHardwareBridge, "lib", "CircuitWeave.Contracts.dll"));
File.Copy(Path.Combine(projectRoot, "rules.txt"), Path.Combine(boundedGraphHardwareBridge, "rules.txt"));
File.Copy(Path.Combine(projectRoot, "embedded.xml"), Path.Combine(boundedGraphHardwareBridge, "embedded.xml"));
File.Copy(Path.Combine(childProjectDirectory, "Helper.cs"), Path.Combine(boundedGraphRoslyn, "Helper.cs"));
File.Copy(Path.Combine(childProjectDirectory, "lib", "CircuitWeave.Contracts.dll"),
    Path.Combine(boundedGraphRoslyn, "lib", "CircuitWeave.Contracts.dll"));
string boundedGraphChildProject = Path.Combine(boundedGraphRoslyn, "Child.csproj");
File.Copy(Path.Combine(childProjectDirectory, "Child.csproj"), boundedGraphChildProject);
string boundedGraphRootProject = Path.Combine(boundedGraphHardwareBridge, "HardwareBridge.csproj");
await File.WriteAllTextAsync(boundedGraphRootProject, graphRootProjectText.Replace(
    "child/Child.csproj", "../Roslyn/Child.csproj", StringComparison.Ordinal));
string implicitBoundaryCapture = Path.Combine(boundedGraphWorkspace, "implicit-boundary.json");
int implicitBoundaryExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", boundedGraphRootProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", implicitBoundaryCapture]);
Check(implicitBoundaryExit == 2 && !File.Exists(implicitBoundaryCapture),
    "omitting --graph-root must retain the original root-project-directory boundary");
string explicitBoundaryCapturePath = Path.Combine(boundedGraphWorkspace, "explicit-boundary.json");
int explicitBoundaryExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", boundedGraphRootProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", explicitBoundaryCapturePath, "--graph-root", boundedGraphWorkspace]);
Check(explicitBoundaryExit == 0 && File.Exists(explicitBoundaryCapturePath),
    "an explicit common graph root must admit a sibling ProjectReference inside that root");
CSharpHlsProjectCaptureResultV1 explicitBoundaryCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(explicitBoundaryCapturePath), captureReadOptions)!;
string expectedRelativeNodeId = "p-" + Sha(Encoding.UTF8.GetBytes("Roslyn/Child.csproj"))[..32];
    Check(explicitBoundaryCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata &&
      explicitBoundaryCapture.Snapshot.LanguageVersion == "15.0" &&
      explicitBoundaryCapture.Snapshot.ProjectReferences!.Single().LanguageVersion == "15.0" &&
      explicitBoundaryCapture.Snapshot.OutputType == "Library" &&
      explicitBoundaryCapture.Snapshot.ProjectReferences!.Single().OutputType == "Library" &&
      explicitBoundaryCapture.GraphRoot == Path.GetFullPath(boundedGraphWorkspace) &&
      explicitBoundaryCapture.Snapshot.SourceRoot == boundedGraphHardwareBridge &&
      explicitBoundaryCapture.Snapshot.ProjectReferences!.Single().SourceRoot == boundedGraphRoslyn &&
      explicitBoundaryCapture.Snapshot.ProjectReferences!.Single().ProjectId == expectedRelativeNodeId,
    "capture v9 must bind each node LangVersion/outputType and incoming edge, pin common graph root, retain per-project roots and derive stable node ids");
CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(explicitBoundaryCapture);
string windowsGraphRoot = @"C:\hls\8080";
CSharpHlsProjectCaptureResultV1 windowsPathCapture = explicitBoundaryCapture with
{
    GraphRoot = windowsGraphRoot,
    Snapshot = explicitBoundaryCapture.Snapshot with
    {
        SourceRoot = windowsGraphRoot + @"\HardwareBridge",
        ProjectReferences = explicitBoundaryCapture.Snapshot.ProjectReferences!.Select(node => node with
        {
            SourceRoot = windowsGraphRoot + @"\Roslyn"
        }).ToArray()
    }
};
CSharpHlsProjectCaptureV1.ValidateGraphRootCapture(windowsPathCapture);
Check(true, "capture graph roots retain canonical Windows absolute paths when validated on a non-Windows route host");
bool escapedWindowsRootRefused = false;
try
{
    CSharpHlsProjectCaptureV1.ValidateGraphRootCapture(windowsPathCapture with
    {
        Snapshot = windowsPathCapture.Snapshot with { SourceRoot = @"C:\outside" }
    });
}
catch (InvalidDataException) { escapedWindowsRootRefused = true; }
Check(escapedWindowsRootRefused, "capture graph root validation refuses Windows paths that escape the captured root");
string outsideBoundaryCapturePath = Path.Combine(boundedGraphWorkspace, "outside-boundary.json");
string outsideBoundaryProject = Path.Combine(boundedGraphHardwareBridge, "Outside.csproj");
await File.WriteAllTextAsync(outsideBoundaryProject, graphRootProjectText.Replace(
    "child/Child.csproj", "../../Outside/Child.csproj", StringComparison.Ordinal));
int outsideBoundaryExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", outsideBoundaryProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", outsideBoundaryCapturePath, "--graph-root", boundedGraphWorkspace]);
Check(outsideBoundaryExit == 2 && !File.Exists(outsideBoundaryCapturePath),
    "an explicit graph root must continue to refuse ProjectReferences escaping that boundary");
string absoluteReferenceProject = Path.Combine(boundedGraphHardwareBridge, "AbsoluteReference.csproj");
await File.WriteAllTextAsync(absoluteReferenceProject, graphRootProjectText.Replace(
    "child/Child.csproj", boundedGraphChildProject.Replace('\\', '/'), StringComparison.Ordinal));
string absoluteReferenceCapture = Path.Combine(boundedGraphWorkspace, "absolute-reference.json");
int absoluteReferenceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", absoluteReferenceProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", absoluteReferenceCapture, "--graph-root", boundedGraphWorkspace]);
Check(absoluteReferenceExit == 2 && !File.Exists(absoluteReferenceCapture),
    "an explicit graph root must not admit absolute ProjectReference Include paths");
string wildcardReferenceProject = Path.Combine(boundedGraphHardwareBridge, "WildcardReference.csproj");
await File.WriteAllTextAsync(wildcardReferenceProject, graphRootProjectText.Replace(
    "child/Child.csproj", "../Roslyn/*.csproj", StringComparison.Ordinal));
string wildcardReferenceCapture = Path.Combine(boundedGraphWorkspace, "wildcard-reference.json");
int wildcardReferenceExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", wildcardReferenceProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", wildcardReferenceCapture, "--graph-root", boundedGraphWorkspace]);
Check(wildcardReferenceExit == 2 && !File.Exists(wildcardReferenceCapture),
    "an explicit graph root must not admit wildcard ProjectReference Include paths");
string wrongBoundaryCapturePath = Path.Combine(boundedGraphWorkspace, "wrong-root.json");
int wrongBoundaryExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", boundedGraphRootProject,
    "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
    "--output", wrongBoundaryCapturePath, "--graph-root", boundedGraphRoslyn]);
Check(wrongBoundaryExit == 2 && !File.Exists(wrongBoundaryCapturePath),
    "an explicit graph root that does not contain the root project must be refused");
string linkedGraphProject = Path.Combine(boundedGraphHardwareBridge, "LinkedProject.csproj");
await File.WriteAllTextAsync(linkedGraphProject, graphRootProjectText.Replace(
    "child/Child.csproj", "linked/Child.csproj", StringComparison.Ordinal));
string linkedGraphDirectory = Path.Combine(boundedGraphHardwareBridge, "linked");
if (TryCreateLinkedDirectory(linkedGraphDirectory, boundedGraphRoslyn))
{
    string linkedBoundaryCapture = Path.Combine(boundedGraphWorkspace, "linked-boundary.json");
    int linkedBoundaryExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project", "--project", linkedGraphProject,
        "--tfm", "net11.0", "--configuration", "Debug", "--reference-pack", referencePack,
        "--output", linkedBoundaryCapture, "--graph-root", boundedGraphWorkspace]);
    Check(linkedBoundaryExit == 2 && !File.Exists(linkedBoundaryCapture),
        "an explicit graph boundary must refuse ProjectReference traversal through a reparse point");
    Directory.Delete(linkedGraphDirectory);
}
Directory.Delete(boundedGraphWorkspace, recursive: true);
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
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode,
    nullableMode: projectCapture.Snapshot.NullableMode!, implicitUsingsMode: projectCapture.Snapshot.ImplicitUsingsMode!,
    languageVersion: projectCapture.Snapshot.LanguageVersion, outputType: projectCapture.Snapshot.OutputType);
var hlsToolchain = new HwToolchainIdentity(CSharpHlsRequestReaderV2.BuildSdkVersion, "15.0", "hwp-scalar-v1", "circt",
    typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
string hlsSnapshotDigest = pinnedHlsInputs.ComputeInputsDigest(hlsToolchain);
var legacyRequestInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode);
string legacyRequestDigest = legacyRequestInputs.ComputeInputsDigest(hlsToolchain);
// A synthetic observer still needs a structurally valid managed image for request validation.
byte[] sandboxAnalyzerBytes = File.ReadAllBytes(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location);
RoslynSandboxBlob sandboxAnalyzer = new("analyzers/Fixture.Generator.dll", sandboxAnalyzerBytes, Sha(sandboxAnalyzerBytes));
var capturedGeneratorInputs = projectCapture.Snapshot.GeneratorInputs! with
{
    Analyzers = [new CSharpHlsSnapshotFileV1(sandboxAnalyzer.SandboxRelativePath, sandboxAnalyzer.Sha256,
        Convert.ToBase64String(sandboxAnalyzerBytes))]
};
var generatorSnapshot = projectCapture.Snapshot with
{
    GeneratorInputs = capturedGeneratorInputs
};
string generatorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(capturedGeneratorInputs);
var pinnedGeneratorInputs = new PinnedRoslynCandidateInputs(projectCapture.Snapshot.PrimarySourcePath,
    projectCapture.Snapshot.AssemblyName, sourceRows, metadataRows, projectCapture.Snapshot.Defines,
    projectCapture.Configuration, projectCapture.TargetFramework, projectCapture.ProjectSha256,
    projectCapture.Snapshot.Coverage, projectCapture.Snapshot.CompileItemMode,
    generatorInputsDigest: generatorInputsDigest,
    nullableMode: projectCapture.Snapshot.NullableMode!, implicitUsingsMode: projectCapture.Snapshot.ImplicitUsingsMode!,
    languageVersion: projectCapture.Snapshot.LanguageVersion, outputType: projectCapture.Snapshot.OutputType);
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
var caseFoldAddRoot = multiRootCompanionSet.Roots.Single(root => root.RootId == "hls-smoke-add") with
{
    RootId = "CoreAdd",
    ModuleName = "HlsAdd",
    SemanticId = "core-add"
};
var caseFoldSubtractRoot = multiRootCompanionSet.Roots.Single(root => root.RootId == "hls-smoke-subtract") with
{
    RootId = "coreSubtract",
    ModuleName = "hlsSubtract",
    SemanticId = "core-subtract"
};
CSharpHlsCompanionSetV1 caseFoldDistinctCompanions = multiRootCompanionSet with
{
    Roots = [caseFoldAddRoot, caseFoldSubtractRoot]
};
byte[] caseFoldDistinctCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(caseFoldDistinctCompanions);
Check(CSharpHlsCompanionSchemas.Parse(caseFoldDistinctCompanionBytes).Roots.Count == 2,
    "companion uniqueness must allow IDs and module names that differ without an ordinal-ignore-case collision");
bool rejectedCaseFoldRootIds = false;
try
{
    _ = CSharpHlsCompanionSchemas.SerializeCanonical(caseFoldDistinctCompanions with
    {
        Roots = [caseFoldAddRoot with { RootId = "CoreAdd" }, caseFoldSubtractRoot with { RootId = "coreadd" }]
    });
}
catch (InvalidDataException) { rejectedCaseFoldRootIds = true; }
Check(rejectedCaseFoldRootIds, "companion root IDs must reject case-fold collisions before binding-lock creation");
bool rejectedCaseFoldModuleNames = false;
try
{
    _ = CSharpHlsCompanionSchemas.SerializeCanonical(caseFoldDistinctCompanions with
    {
        Roots = [caseFoldAddRoot with { ModuleName = "HlsAdd" }, caseFoldSubtractRoot with { ModuleName = "hlsadd" }]
    });
}
catch (InvalidDataException) { rejectedCaseFoldModuleNames = true; }
Check(rejectedCaseFoldModuleNames, "companion module names must reject case-fold collisions before binding-lock creation");
var legacyMultiRootCompanionSet = multiRootCompanionSet with { SnapshotSha256 = legacyRequestDigest };
byte[] legacyMultiRootCompanionSource = CSharpHlsCompanionCSharpSourceV1.Generate(legacyMultiRootCompanionSet);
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
// When no native tool is configured, exercise the production route with a
// syntactically valid pin to a deliberately absent executable. A qualified
// isolated ToolBridge must be required before this path can be launched.
if (string.IsNullOrWhiteSpace(firtoolPath) && OperatingSystem.IsLinux())
    firtoolPath = Path.Combine(Path.GetTempPath(), "cw-int05-firtool-pin-only-" + Guid.NewGuid().ToString("N"));
var hlsProducerToolchain = new CSharpHlsToolchainV1(CSharpHlsRequestReaderV2.BuildSdkVersion,
    "15.0", typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString(),
    CirctExecutablePath: string.IsNullOrWhiteSpace(firtoolPath) ? null : firtoolPath,
    CirctExecutableSha256: string.IsNullOrWhiteSpace(firtoolPath)
        ? null : CirctScalarCandidateEmitter.QualifiedExecutableSha256);
var positiveRequest = new CSharpHlsRequestV2(CSharpHlsRequestReaderV2.Schema, CSharpHlsRequestReaderV2.Profile,
    projectCapture.Configuration,
    projectCapture.Snapshot with
    {
        SourceRoot = @"C:\cw-hls\fixture", GeneratorInputs = null,
        NullableMode = null, ImplicitUsingsMode = null, LanguageVersion = null,
        OutputType = null
    },
    new CSharpHlsRootSelectorV1("HlsSmoke.Logic", "Add", ["System.UInt32", "System.UInt32"], "System.UInt32"),
    new CSharpHlsIntentV1("hls_add", "hls-smoke-add", 32, "unsigned"),
    new CSharpHlsTargetV1("generic", "portable"),
    hlsProducerToolchain,
    new CSharpHlsSourceIdentityV1("https://example.invalid/cw-hls-smoke", "0123456789abcdef0123456789abcdef01234567"),
    new CSharpHlsCompanionPayloadV1(Sha(legacyMultiRootCompanionSource), Convert.ToBase64String(legacyMultiRootCompanionSource)));
var generatedSourceEntries = generatedManifest.ToSnapshotEntries();
var generatedSnapshot = generatedManifest.AttachToSnapshot(generatorSnapshot,
    positiveRequest.Configuration, hlsToolchain, sandboxRequest);
var attachCapture = projectCapture with { Snapshot = generatorSnapshot with
{
    NullableMode = projectCapture.Snapshot.NullableMode,
    ImplicitUsingsMode = projectCapture.Snapshot.ImplicitUsingsMode,
    LanguageVersion = projectCapture.Snapshot.LanguageVersion
} };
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
        zeroOutputSnapshot.GeneratorObservation.Evidence, zeroOutputSnapshot.GeneratorObservation.Execution),
    nullableMode: zeroOutputSnapshot.NullableMode!, implicitUsingsMode: zeroOutputSnapshot.ImplicitUsingsMode!,
    languageVersion: zeroOutputSnapshot.LanguageVersion, outputType: zeroOutputSnapshot.OutputType);
string zeroOutputDigest = zeroOutputInputs.ComputeInputsDigest(hlsToolchain);
byte[] zeroOutputCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(
    multiRootCompanionSet with { SnapshotSha256 = zeroOutputDigest });
byte[] zeroOutputCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(projectCapture with { Snapshot = zeroOutputSnapshot },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
byte[] zeroOutputRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
    Snapshot = zeroOutputSnapshot,
    CaptureSha256 = Sha(zeroOutputCaptureBytes),
    Companion = new(Sha(zeroOutputCompanion), Convert.ToBase64String(zeroOutputCompanion))
});
CSharpHlsRequestResultV2 zeroOutputRead = CSharpHlsRequestReaderV2.Read(
    zeroOutputRequest, Sha(zeroOutputRequest));
Check(zeroOutputRead.Status == "Refused" && zeroOutputRead.Code == "CWHLS1017" &&
      zeroOutputSnapshot.GeneratorObservation is { Evidence: "StructuralOnly", Execution: "NotEstablished", GeneratedSourceCount: 0 },
    $"request v8 must not treat a structural zero-output claim as confirmed execution: status={zeroOutputRead.Status}, code={zeroOutputRead.Code}, message={zeroOutputRead.Message}");
var preObservationContext = new CSharpHlsSemanticRequestContextV1(
    CSharpHlsSemanticRequestFactoryV1.ContextSchema, positiveRequest.ProfileId, positiveRequest.Configuration,
    positiveRequest.Root, positiveRequest.Intent, positiveRequest.Target, positiveRequest.Toolchain,
    positiveRequest.SourceIdentity, Sha(companionJson), companionJson);
var observedCapture = projectCapture with { Snapshot = zeroOutputSnapshot };
byte[] observedCaptureBytes = zeroOutputCaptureBytes;
byte[] preObservationContextBytes = JsonSerializer.SerializeToUtf8Bytes(preObservationContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
CSharpHlsSemanticContextBindingResultV1 reboundContext = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    observedCaptureBytes, Sha(observedCaptureBytes), preObservationContextBytes);
Check(reboundContext.Status == "Refused" && reboundContext.Code == "CWHLS1017" && reboundContext.ContextBytes is null,
    $"Core companion binder must refuse structural-only zero-output evidence: {reboundContext.Code} {reboundContext.Message}");
CSharpHlsSemanticRequestFactoryResultV1 structuralOnlyZeroFactory = CSharpHlsSemanticRequestFactoryV1.Create(
    observedCaptureBytes, Sha(observedCaptureBytes), preObservationContext);
Check(structuralOnlyZeroFactory.Status == "Refused" && structuralOnlyZeroFactory.Code == "CWHLS1017" &&
      structuralOnlyZeroFactory.RequestBytes is null,
    "Core semantic request factory must continue refusing structural-only zero-output observations without a trusted attestation");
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
var csharp13GeneratorCapture = projectCapture with
{ Snapshot = projectCapture.Snapshot with { LanguageVersion = "13.0" } };
RoslynGeneratorSandboxRequest csharp13GeneratorRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(csharp13GeneratorCapture, generatorHostPins,
        out _);
using (JsonDocument csharp13GeneratorProfile = JsonDocument.Parse(csharp13GeneratorRequest.Profile.Bytes))
    Check(csharp13GeneratorProfile.RootElement.GetProperty("languageVersion").GetString() == "13.0",
        "generator execution profile must preserve the captured project LangVersion");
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
Check(reorderedBinding.Status == "Refused" && reorderedBinding.Code == "CWHLS1017",
    $"Core semantic factory must require signed zero-output attestation after preserving capture source order: {reorderedBinding.Code} {reorderedBinding.Message}");
CSharpHlsSemanticContextBindingResultV1 refusedRebind = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    observedCaptureBytes, new string('0', 64), preObservationContextBytes);
Check(refusedRebind.Status == "Refused" && refusedRebind.Code == "CWHLS1001" && refusedRebind.ContextBytes is null,
    "Core companion binder must refuse a capture whose external SHA pin differs");
byte[] changedZeroObservationRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
        Snapshot = zeroOutputSnapshot with
        {
            GeneratorObservation = zeroOutputSnapshot.GeneratorObservation! with
            { SandboxRequestSha256 = new string('f', 64) }
        },
        CaptureSha256 = Sha(zeroOutputCaptureBytes),
        Companion = new(Sha(zeroOutputCompanion), Convert.ToBase64String(zeroOutputCompanion))
    });
Check(CSharpHlsRequestReaderV2.Read(changedZeroObservationRequest, Sha(changedZeroObservationRequest)).Status == "Refused",
    "request v12 must fail closed when a zero-output observation request digest differs from its companion-bound compiler digest");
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
      (malformedAttachError.ToString().Contains("complete supported SDK project capture", StringComparison.Ordinal) ||
       malformedAttachError.ToString().Contains("Capture v6 requires a supported effective root LangVersion", StringComparison.Ordinal)),
    "attach-generated CLI must refuse a correctly pinned but incomplete capture envelope with a schema-specific diagnostic");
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
    generatorInputsDigest: generatorInputsDigest,
    nullableMode: generatedSnapshot.NullableMode!, implicitUsingsMode: generatedSnapshot.ImplicitUsingsMode!,
    languageVersion: generatedSnapshot.LanguageVersion, outputType: generatedSnapshot.OutputType);
string generatedSnapshotDigest = generatedPinnedInputs.ComputeInputsDigest(hlsToolchain);
byte[] generatedBoundCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(companionSet with
    { SnapshotSha256 = generatedSnapshotDigest });
byte[] generatedCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(projectCapture with { Snapshot = generatedSnapshot },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
var generatedRequest = positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
    Snapshot = generatedSnapshot,
    CaptureSha256 = Sha(generatedCaptureBytes),
    Companion = new(Sha(generatedBoundCompanion), Convert.ToBase64String(generatedBoundCompanion))
};
byte[] generatedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(generatedRequest);
CSharpHlsRequestResultV2 generatedRequestRead = CSharpHlsRequestReaderV2.Read(
    generatedRequestBytes, Sha(generatedRequestBytes));
Check(generatedRequestRead.Status == "Refused" && generatedRequestRead.Code == "CWHLS1017",
    $"request v13 without generator attestation must refuse: {generatedRequestRead.Code} {generatedRequestRead.Message}");
string generatedPublicKeyPath = Path.Combine(projectRoot, "fixture-v13-public.pem");
byte[] generatedPublicKey;
// Synthetic issuer and receipt exercise the consumer's binding only.
using (ECDsa generatedRequestKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    generatedPublicKey = Encoding.UTF8.GetBytes(generatedRequestKey.ExportSubjectPublicKeyInfoPem());
    await File.WriteAllBytesAsync(generatedPublicKeyPath, generatedPublicKey);
    var signed = RoslynGeneratorExecutionAttestationV1Codec.Sign("fixture-v13-issuer",
        generatedRequestKey.ExportPkcs8PrivateKeyPem(), Sha(sandboxRequestDocument),
        observerInputSnapshotDigest, generatedManifestBytes, generatedManifest.Sources.Count,
        sandboxRequest, sandboxResult.Receipt, DateTimeOffset.UtcNow);
    var signedSnapshot = generatedSnapshot with { GeneratorAttestation = signed };
    byte[] signedCapture = JsonSerializer.SerializeToUtf8Bytes(projectCapture with { Snapshot = signedSnapshot },
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
    var signedRequest = generatedRequest with { Snapshot = signedSnapshot, CaptureSha256 = Sha(signedCapture) };
    byte[] signedRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(signedRequest);
    generatedRequestRead = CSharpHlsRequestReaderV2.Read(signedRequestBytes, Sha(signedRequestBytes));
    generatedRequest = signedRequest;
    generatedRequestBytes = signedRequestBytes;
}
Check(generatedRequestRead.Status == "Ready" && generatedRequestRead.SnapshotDigest == generatedSnapshotDigest &&
      generatedRequestRead.Inputs?.ComputeInputsDigest(hlsToolchain) == generatedSnapshotDigest,
    $"request v13 must bind captured analyzer dependencies, project LangVersion/outputType, generator inputs and generated-source lineage in its compiler digest: {generatedRequestRead.Code} {generatedRequestRead.Message}");
var legacyRequestWithDependencies = generatedRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithGeneratorInputs,
    CaptureSha256 = null,
    Snapshot = generatedSnapshot with
    {
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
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
            "--producer-source-snapshot-sha256", producerSourceSnapshotShaForTests,
            "--generator-attestation-public-key", generatedPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(generatedPublicKey),
            "--generator-attestation-key-id", "fixture-v13-issuer",
            "--root-sandbox-request", attachRequestPath, "--root-sandbox-request-sha256", Sha(attachRequestBytes)]);
    }
    finally { Console.SetOut(generatedOutputOriginal); }
    Check(generatedProducerExit == 0,
        "request v4 must flow through the shared producer and publish: " + generatedOutput);
    using JsonDocument generatedReceipt = JsonDocument.Parse(generatedOutput.ToString());
    JsonElement generatedReceiptView = generatedReceipt.RootElement.GetProperty("receipt");
    Check(!generatedReceiptView.TryGetProperty("generatedSources", out _) &&
          generatedReceiptView.GetProperty("requestSha256").GetString() == Sha(generatedRequestBytes),
        "bounded producer receipt must bind the canonical request carrying full generator lineage without duplicating unbounded rows");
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
    JsonElement generatedCaptureVerification = generatedInventory.RootElement.GetProperty("captureVerification");
    Check(generatedIdentity.GetProperty("path").GetString() == generatedSourceEntries.Single().Path &&
          generatedIdentity.GetProperty("sha256").GetString() == generatedSourceEntries.Single().Sha256 &&
          generatedIdentity.GetProperty("generator").GetString() == generatedSourceEntries.Single().GeneratorTypeIdentity &&
          generatedCaptureVerification.GetProperty("sourceCaptureSha256").GetString() == generatedRequest.CaptureSha256 &&
          generatedCaptureVerification.GetProperty("rootProject").GetString() == "matched" &&
          generatedCaptureVerification.GetProperty("sourceCaptureSha256").GetString() !=
              generatedCaptureVerification.GetProperty("semanticReportSha256").GetString() &&
          generatedCaptured.RootElement.GetProperty("generatedFiles").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == generatedSourceEntries.Single().Path &&
              Convert.FromBase64String(file.GetProperty("bytes").GetString()!).SequenceEqual(generatedBySandbox)) &&
          !generatedCaptured.RootElement.GetProperty("files").EnumerateArray().Any(file =>
              file.GetProperty("path").GetString() == generatedSourceEntries.Single().Path),
        "capture-backed Studio bundle must bind exact capture bytes SHA and keep generated identity/bytes separate from ordinary sources");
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
    NullableMode = null,
    ImplicitUsingsMode = null,
    LanguageVersion = null,
        OutputType = null,
    ProjectReferences = projectGraphCapture.Snapshot.ProjectReferences!.Select(node => node with
    {
        SourceRoot = @"C:\cw-hls\graph-fixture\child",
        GeneratorInputs = null,
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
        GlobalPropertiesToRemove = null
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

var graphV15Child = graphChild with
{
    TargetFramework = "net10.0",
    MetadataReferences = graphChild.MetadataReferences.Select(file => file with
    {
        Path = file.Path.Replace("refs/net11.0/", "refs/net10.0/", StringComparison.Ordinal)
    }).ToArray(),
    GlobalPropertiesToRemove = ["BaseIntermediateOutputPath", "OutputPath"],
    GeneratedSources = [], NullableMode = "disable", ImplicitUsingsMode = "disable",
    LanguageVersion = "15.0", OutputType = "Library"
};
var graphV15Snapshot = graphSnapshot with
{
    ProjectReferences = [graphV15Child], GeneratedSources = [],
    NullableMode = "disable", ImplicitUsingsMode = "disable", LanguageVersion = "15.0", OutputType = "Library"
};
PinnedRoslynProjectNodeV1 graphV15ChildInput = new(graphV15Child.ProjectId, graphV15Child.AssemblyName,
    graphV15Child.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15Child.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15Child.Defines, projectSha256: graphV15Child.ProjectSha256,
    targetFramework: graphV15Child.TargetFramework, configuration: graphV15Child.Configuration,
    generatedSources: [], nullableMode: graphV15Child.NullableMode!,
    implicitUsingsMode: graphV15Child.ImplicitUsingsMode!,
    languageVersion: graphV15Child.LanguageVersion, outputType: graphV15Child.OutputType,
    globalPropertiesToRemove: graphV15Child.GlobalPropertiesToRemove);
PinnedRoslynCandidateInputs graphV15Inputs = new(graphV15Snapshot.PrimarySourcePath,
    graphV15Snapshot.AssemblyName,
    graphV15Snapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15Snapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15Snapshot.Defines, projectGraphCapture.Configuration, graphV15Snapshot.TargetFramework,
    graphV15Snapshot.ProjectSha256, graphV15Snapshot.Coverage, graphV15Snapshot.CompileItemMode,
    [graphV15ChildInput], [], nullableMode: graphV15Snapshot.NullableMode!,
    implicitUsingsMode: graphV15Snapshot.ImplicitUsingsMode!,
    languageVersion: graphV15Snapshot.LanguageVersion, outputType: graphV15Snapshot.OutputType);
string graphV15Digest = graphV15Inputs.ComputeInputsDigest(hlsToolchain);
byte[] graphV15Companion = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = graphV15Digest
});
byte[] graphV15RequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    Snapshot = graphV15Snapshot,
    CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15")),
    Companion = new(Sha(graphV15Companion), Convert.ToBase64String(graphV15Companion))
});
CSharpHlsRequestResultV2 graphV15Read = CSharpHlsRequestReaderV2.Read(graphV15RequestBytes, Sha(graphV15RequestBytes));
Check(graphV15Read.Status == "Ready" && graphV15Read.Inputs?.ComputeInputsDigest(hlsToolchain) == graphV15Digest,
    $"request v15 must accept a node-specific net10.0 TFM and bind edge property removals: {graphV15Read.Status} {graphV15Read.Code} {graphV15Read.Message}");
var graphV15EmptyChild = graphV15Child with { GlobalPropertiesToRemove = [] };
var graphV15EmptySnapshot = graphV15Snapshot with { ProjectReferences = [graphV15EmptyChild] };
PinnedRoslynProjectNodeV1 graphV15EmptyChildInput = new(graphV15EmptyChild.ProjectId,
    graphV15EmptyChild.AssemblyName,
    graphV15EmptyChild.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15EmptyChild.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15EmptyChild.Defines, projectSha256: graphV15EmptyChild.ProjectSha256,
    targetFramework: graphV15EmptyChild.TargetFramework, configuration: graphV15EmptyChild.Configuration,
    generatedSources: [], nullableMode: graphV15EmptyChild.NullableMode!,
    implicitUsingsMode: graphV15EmptyChild.ImplicitUsingsMode!,
    languageVersion: graphV15EmptyChild.LanguageVersion, outputType: graphV15EmptyChild.OutputType,
    globalPropertiesToRemove: []);
PinnedRoslynCandidateInputs graphV15EmptyInputs = new(graphV15EmptySnapshot.PrimarySourcePath,
    graphV15EmptySnapshot.AssemblyName,
    graphV15EmptySnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15EmptySnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV15EmptySnapshot.Defines, projectGraphCapture.Configuration, graphV15EmptySnapshot.TargetFramework,
    graphV15EmptySnapshot.ProjectSha256, graphV15EmptySnapshot.Coverage, graphV15EmptySnapshot.CompileItemMode,
    [graphV15EmptyChildInput], [], nullableMode: graphV15EmptySnapshot.NullableMode!,
    implicitUsingsMode: graphV15EmptySnapshot.ImplicitUsingsMode!,
    languageVersion: graphV15EmptySnapshot.LanguageVersion, outputType: graphV15EmptySnapshot.OutputType);
string graphV15EmptyDigest = graphV15EmptyInputs.ComputeInputsDigest(hlsToolchain);
byte[] graphV15EmptyCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = graphV15EmptyDigest
});
byte[] graphV15EmptyRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    Snapshot = graphV15EmptySnapshot,
    CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15 empty edge")),
    Companion = new(Sha(graphV15EmptyCompanion), Convert.ToBase64String(graphV15EmptyCompanion))
});
CSharpHlsRequestResultV2 graphV15EmptyRead = CSharpHlsRequestReaderV2.Read(
    graphV15EmptyRequestBytes, Sha(graphV15EmptyRequestBytes));
Check(graphV15EmptyRead.Status == "Ready" && graphV15EmptyRead.Inputs?.ComputeInputsDigest(hlsToolchain) == graphV15EmptyDigest,
    $"request v15 must canonically bind an explicit empty edge property list: {graphV15EmptyRead.Status} {graphV15EmptyRead.Code} {graphV15EmptyRead.Message}");
JsonNode graphV14EdgeSmuggling = JsonNode.Parse(graphV15RequestBytes)!;
graphV14EdgeSmuggling["schemaVersion"] = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType;
byte[] graphV14EdgeSmugglingBytes = JsonSerializer.SerializeToUtf8Bytes(graphV14EdgeSmuggling);
CSharpHlsRequestResultV2 graphV14EdgeSmugglingRead = CSharpHlsRequestReaderV2.Read(
    graphV14EdgeSmugglingBytes, Sha(graphV14EdgeSmugglingBytes));
Check(graphV14EdgeSmugglingRead.Status == "Refused" && graphV14EdgeSmugglingRead.Code == "CWHLS1024",
    "request schemas before v15 must reject explicit ProjectReference edge metadata");
JsonNode graphV14NullEdgeSmuggling = JsonNode.Parse(graphV15RequestBytes)!;
graphV14NullEdgeSmuggling["schemaVersion"] = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType;
graphV14NullEdgeSmuggling["snapshot"]!["projectReferences"]![0]!["globalPropertiesToRemove"] = null;
byte[] graphV14NullEdgeSmugglingBytes = JsonSerializer.SerializeToUtf8Bytes(graphV14NullEdgeSmuggling);
CSharpHlsRequestResultV2 graphV14NullEdgeSmugglingRead = CSharpHlsRequestReaderV2.Read(
    graphV14NullEdgeSmugglingBytes, Sha(graphV14NullEdgeSmugglingBytes));
Check(graphV14NullEdgeSmugglingRead.Status == "Refused" && graphV14NullEdgeSmugglingRead.Code == "CWHLS1024",
    "request schemas before v15 must reject an explicitly null ProjectReference edge metadata field");
var mutatedGraphV15Snapshot = graphV15Snapshot with
{
    ProjectReferences = [graphV15Child with { GlobalPropertiesToRemove = ["OutputPath", "BaseIntermediateOutputPath"] }]
};
byte[] malformedGraphV15Bytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    Snapshot = mutatedGraphV15Snapshot,
    CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15")),
    Companion = new(Sha(graphV15Companion), Convert.ToBase64String(graphV15Companion))
});
CSharpHlsRequestResultV2 malformedGraphV15Read = CSharpHlsRequestReaderV2.Read(
    malformedGraphV15Bytes, Sha(malformedGraphV15Bytes));
Check(malformedGraphV15Read.Status == "Refused",
    "request v15 must reject noncanonical edge property ordering");
foreach (string[] invalidProperties in new[]
{
    new[] { "Prøperty" },
    new[] { "OutputPath", "outputpath" }
})
{
    var invalidNodeMetadataSnapshot = graphV15Snapshot with
    {
        ProjectReferences = [graphV15Child with { GlobalPropertiesToRemove = invalidProperties }]
    };
    byte[] invalidNodeMetadataBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
        Snapshot = invalidNodeMetadataSnapshot,
        CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15")),
        Companion = new(Sha(graphV15Companion), Convert.ToBase64String(graphV15Companion))
    });
    Check(CSharpHlsRequestReaderV2.Read(invalidNodeMetadataBytes, Sha(invalidNodeMetadataBytes)).Status == "Refused",
        "request v15 must reject non-ASCII or case-insensitively duplicate edge property identifiers");
}
byte[] changedCanonicalGraphV15Bytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    Snapshot = graphV15Snapshot with
    {
        ProjectReferences = [graphV15Child with { GlobalPropertiesToRemove = ["BaseIntermediateOutputPath"] }]
    },
    CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15")),
    Companion = new(Sha(graphV15Companion), Convert.ToBase64String(graphV15Companion))
});
Check(CSharpHlsRequestReaderV2.Read(changedCanonicalGraphV15Bytes, Sha(changedCanonicalGraphV15Bytes)).Status == "Refused",
    "request v15 compiler snapshot digest must change when a canonical edge property list changes");
var graphV16Child = netstandardChildNode with
{
    GlobalPropertiesToRemove = [], GeneratedSources = [], GeneratorInputs = null,
    GeneratorObservation = null, GeneratorAttestation = null,
    NullableMode = "disable", ImplicitUsingsMode = "disable", LanguageVersion = "15.0", OutputType = "Library"
};
var graphV16Snapshot = graphSnapshot with
{
    ProjectReferences = [graphV16Child], GeneratedSources = [], GeneratorInputs = null,
    GeneratorObservation = null, GeneratorAttestation = null,
    NullableMode = "disable", ImplicitUsingsMode = "disable", LanguageVersion = "15.0", OutputType = "Library"
};
PinnedRoslynProjectNodeV1 graphV16ChildInput = new(graphV16Child.ProjectId, graphV16Child.AssemblyName,
    graphV16Child.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV16Child.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV16Child.Defines, projectSha256: graphV16Child.ProjectSha256,
    targetFramework: graphV16Child.TargetFramework, configuration: graphV16Child.Configuration,
    generatedSources: [], nullableMode: graphV16Child.NullableMode!,
    implicitUsingsMode: graphV16Child.ImplicitUsingsMode!,
    languageVersion: graphV16Child.LanguageVersion, outputType: graphV16Child.OutputType,
    globalPropertiesToRemove: graphV16Child.GlobalPropertiesToRemove,
    frameworkReferenceProfile: graphV16Child.FrameworkReferenceProfile);
PinnedRoslynCandidateInputs graphV16Inputs = new(graphV16Snapshot.PrimarySourcePath,
    graphV16Snapshot.AssemblyName,
    graphV16Snapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV16Snapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphV16Snapshot.Defines, projectGraphCapture.Configuration, graphV16Snapshot.TargetFramework,
    graphV16Snapshot.ProjectSha256, graphV16Snapshot.Coverage, graphV16Snapshot.CompileItemMode,
    [graphV16ChildInput], [], nullableMode: graphV16Snapshot.NullableMode!,
    implicitUsingsMode: graphV16Snapshot.ImplicitUsingsMode!,
    languageVersion: graphV16Snapshot.LanguageVersion, outputType: graphV16Snapshot.OutputType);
string graphV16Digest = graphV16Inputs.ComputeInputsDigest(hlsToolchain);
byte[] graphV16Companion = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = graphV16Digest
});
byte[] graphV16RequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithFrameworkReferenceProfile,
    Snapshot = graphV16Snapshot,
    CaptureSha256 = Sha(await File.ReadAllBytesAsync(netstandardGraphCapturePath)),
    Companion = new(Sha(graphV16Companion), Convert.ToBase64String(graphV16Companion))
});
CSharpHlsRequestResultV2 graphV16Read = CSharpHlsRequestReaderV2.Read(graphV16RequestBytes, Sha(graphV16RequestBytes));
Check(graphV16Read.Status == "Ready" && graphV16Read.Inputs?.ComputeInputsDigest(hlsToolchain) == graphV16Digest,
    $"request v16 must bind the exact netstandard closure into the canonical graph digest: {graphV16Read.Status} {graphV16Read.Code} {graphV16Read.Message}");
JsonNode missingV16Profile = JsonNode.Parse(graphV16RequestBytes)!;
missingV16Profile["snapshot"]!["projectReferences"]![0]!["frameworkReferenceProfile"] = null;
byte[] missingV16ProfileBytes = JsonSerializer.SerializeToUtf8Bytes(missingV16Profile);
Check(CSharpHlsRequestReaderV2.Read(missingV16ProfileBytes, Sha(missingV16ProfileBytes)).Status == "Refused",
    "request v16 must refuse a netstandard node with its typed framework profile removed");
byte[] missingGraphV15MetadataBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    Snapshot = graphV15Snapshot with
    {
        ProjectReferences = [graphV15Child with { GlobalPropertiesToRemove = null }]
    },
    CaptureSha256 = Sha(Encoding.UTF8.GetBytes("synthetic graph capture v15")),
    Companion = new(Sha(graphV15Companion), Convert.ToBase64String(graphV15Companion))
});
Check(CSharpHlsRequestReaderV2.Read(missingGraphV15MetadataBytes, Sha(missingGraphV15MetadataBytes)).Status == "Refused",
    "request v15 must refuse a graph node with missing incoming-edge metadata");
var graphWithNodeInputsSnapshot = graphWithInputsCapture.Snapshot with
{
    SourceRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw-hls-graph-fixture-inputs")),
    GeneratedSources = [],
    GeneratorInputs = graphWithInputsCapture.Snapshot.GeneratorInputs! with { Analyzers = [] },
    ProjectReferences = graphWithInputsCapture.Snapshot.ProjectReferences!.Select(node => node with
    {
        SourceRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cw-hls-graph-fixture-inputs", "child")),
        GeneratedSources = [],
        GeneratorInputs = node.GeneratorInputs! with { Analyzers = [] },
        GlobalPropertiesToRemove = null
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
    generatorInputsSha256: childGeneratorInputsDigest,
    nullableMode: graphWithNodeInputsChild.NullableMode!,
    implicitUsingsMode: graphWithNodeInputsChild.ImplicitUsingsMode!,
    languageVersion: graphWithNodeInputsChild.LanguageVersion, outputType: graphWithNodeInputsChild.OutputType);
string rootGraphGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(
    graphWithNodeInputsSnapshot.GeneratorInputs!);
PinnedRoslynCandidateInputs graphWithNodeInputs = new(graphWithNodeInputsSnapshot.PrimarySourcePath,
    graphWithNodeInputsSnapshot.AssemblyName,
    graphWithNodeInputsSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    graphWithNodeInputsSnapshot.Defines, "Debug", graphWithNodeInputsSnapshot.TargetFramework,
    graphWithNodeInputsSnapshot.ProjectSha256, graphWithNodeInputsSnapshot.Coverage,
    graphWithNodeInputsSnapshot.CompileItemMode, [graphWithNodeInputsChildPinned], [], rootGraphGeneratorInputsDigest,
    nullableMode: graphWithNodeInputsSnapshot.NullableMode!,
    implicitUsingsMode: graphWithNodeInputsSnapshot.ImplicitUsingsMode!,
    languageVersion: graphWithNodeInputsSnapshot.LanguageVersion, outputType: graphWithNodeInputsSnapshot.OutputType);
string graphWithNodeInputsDigest = graphWithNodeInputs.ComputeInputsDigest(hlsToolchain);
byte[] graphWithNodeCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
{
    SnapshotSha256 = graphWithNodeInputsDigest
});
byte[] graphWithNodeCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(
    graphWithInputsCapture with { Snapshot = graphWithNodeInputsSnapshot },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
byte[] graphWithNodeRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
    Snapshot = graphWithNodeInputsSnapshot,
    CaptureSha256 = Sha(graphWithNodeCaptureBytes),
    Companion = new(Sha(graphWithNodeCompanionBytes), Convert.ToBase64String(graphWithNodeCompanionBytes))
});
CSharpHlsRequestResultV2 graphWithNodeInputsRead = CSharpHlsRequestReaderV2.Read(
    graphWithNodeRequestBytes, Sha(graphWithNodeRequestBytes));
Check(graphWithNodeInputsRead.Status == "Ready" &&
      graphWithNodeInputsRead.SnapshotDigest == graphWithNodeInputsDigest &&
      graphWithNodeInputsRead.Inputs?.ComputeInputsDigest(hlsToolchain) == graphWithNodeInputsDigest,
    $"request v13 must bind per-node LangVersion/outputType and generator inputs: status={graphWithNodeInputsRead.Status}, code={graphWithNodeInputsRead.Code}, message={graphWithNodeInputsRead.Message}");
byte[] unobservedProjectAnalyzer = BuildFixtureGeneratorImage();
var unobservedProjectAnalyzerSnapshot = graphWithNodeInputsSnapshot with
{
    ProjectReferences = graphWithNodeInputsSnapshot.ProjectReferences!.Select(node => node with
    {
        GeneratorInputs = node.GeneratorInputs! with
        {
            Analyzers = [new CSharpHlsSnapshotFileV1("analyzers/project/Unobserved.dll",
                Sha(unobservedProjectAnalyzer), Convert.ToBase64String(unobservedProjectAnalyzer))]
        }
    }).ToArray()
};
byte[] unobservedProjectAnalyzerCapture = JsonSerializer.SerializeToUtf8Bytes(
    graphWithInputsCapture with { Snapshot = unobservedProjectAnalyzerSnapshot },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
byte[] unobservedProjectAnalyzerRequest = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
    Snapshot = unobservedProjectAnalyzerSnapshot,
    CaptureSha256 = Sha(unobservedProjectAnalyzerCapture)
});
CSharpHlsRequestResultV2 unobservedProjectAnalyzerRead = CSharpHlsRequestReaderV2.Read(
    unobservedProjectAnalyzerRequest, Sha(unobservedProjectAnalyzerRequest));
Check(unobservedProjectAnalyzerRead.Status == "Refused" && unobservedProjectAnalyzerRead.Code == "CWHLS1017",
    $"request v12 must preserve CWHLS1017 for an analyzer-bearing project node without generated bytes or a zero-output observation: {unobservedProjectAnalyzerRead.Status} {unobservedProjectAnalyzerRead.Code} {unobservedProjectAnalyzerRead.Message}");
byte[] sdkDiagnosticAnalyzerImage = BuildFixtureDiagnosticAnalyzerImage();
var sdkDiagnosticAnalyzerRow = new CSharpHlsSnapshotFileV1(
    "analyzers/sdk/Microsoft.NET.Sdk/analyzers/Microsoft.CodeAnalysis.NetAnalyzers.dll",
    Sha(sdkDiagnosticAnalyzerImage), Convert.ToBase64String(sdkDiagnosticAnalyzerImage));
foreach ((string Schema, bool CompilerProfile) in new[]
         {
             (CSharpHlsRequestReaderV2.SchemaWithProjectNodeGeneratorInputs, false),
             (CSharpHlsRequestReaderV2.SchemaWithCompilerProfile, true)
         })
{
    CSharpHlsGeneratorInputCaptureV1 sdkAnalyzerInputs = graphWithNodeInputsChild.GeneratorInputs! with
    {
        Analyzers = [sdkDiagnosticAnalyzerRow],
        AnalyzerDependencies = []
    };
    CSharpHlsProjectNodeSnapshotV1 sdkAnalyzerNode = graphWithNodeInputsChild with
    {
        GeneratedSources = [],
        GeneratorInputs = sdkAnalyzerInputs,
        GeneratorObservation = null,
        GeneratorAttestation = null,
        NullableMode = CompilerProfile ? graphWithNodeInputsChild.NullableMode : null,
        ImplicitUsingsMode = CompilerProfile ? graphWithNodeInputsChild.ImplicitUsingsMode : null,
        LanguageVersion = null,
        OutputType = null
    };
    CSharpHlsSnapshotV1 sdkAnalyzerSnapshot = graphWithNodeInputsSnapshot with
    {
        GeneratedSources = [],
        GeneratorObservation = null,
        GeneratorAttestation = null,
        NullableMode = CompilerProfile ? graphWithNodeInputsSnapshot.NullableMode : null,
        ImplicitUsingsMode = CompilerProfile ? graphWithNodeInputsSnapshot.ImplicitUsingsMode : null,
        LanguageVersion = null,
        OutputType = null,
        ProjectReferences = [sdkAnalyzerNode]
    };
    PinnedRoslynProjectNodeV1 pinnedSdkAnalyzerNode = new(sdkAnalyzerNode.ProjectId,
        sdkAnalyzerNode.AssemblyName,
        sdkAnalyzerNode.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        sdkAnalyzerNode.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        sdkAnalyzerNode.Defines, projectSha256: sdkAnalyzerNode.ProjectSha256,
        targetFramework: sdkAnalyzerNode.TargetFramework, configuration: sdkAnalyzerNode.Configuration,
        generatorInputsSha256: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(sdkAnalyzerInputs),
        nullableMode: sdkAnalyzerNode.NullableMode ?? "disable",
        implicitUsingsMode: sdkAnalyzerNode.ImplicitUsingsMode ?? "disable");
    string sdkAnalyzerRootInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(
        sdkAnalyzerSnapshot.GeneratorInputs!);
    PinnedRoslynCandidateInputs sdkAnalyzerPinnedInputs = new(sdkAnalyzerSnapshot.PrimarySourcePath,
        sdkAnalyzerSnapshot.AssemblyName,
        sdkAnalyzerSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        sdkAnalyzerSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        sdkAnalyzerSnapshot.Defines, "Debug", sdkAnalyzerSnapshot.TargetFramework,
        sdkAnalyzerSnapshot.ProjectSha256, sdkAnalyzerSnapshot.Coverage, sdkAnalyzerSnapshot.CompileItemMode,
        [pinnedSdkAnalyzerNode], [], sdkAnalyzerRootInputsDigest,
        nullableMode: sdkAnalyzerSnapshot.NullableMode ?? "disable",
        implicitUsingsMode: sdkAnalyzerSnapshot.ImplicitUsingsMode ?? "disable");
    string sdkAnalyzerSnapshotDigest = sdkAnalyzerPinnedInputs.ComputeInputsDigest(hlsToolchain);
    byte[] sdkAnalyzerCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
    {
        SnapshotSha256 = sdkAnalyzerSnapshotDigest
    });
    byte[] sdkAnalyzerRequest = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = Schema,
        Snapshot = sdkAnalyzerSnapshot,
        CaptureSha256 = CompilerProfile ? Sha(Encoding.UTF8.GetBytes("synthetic capture with unobserved SDK analyzer")) : null,
        Companion = new(Sha(sdkAnalyzerCompanion), Convert.ToBase64String(sdkAnalyzerCompanion))
    });
    CSharpHlsRequestResultV2 sdkAnalyzerRead = CSharpHlsRequestReaderV2.Read(
        sdkAnalyzerRequest, Sha(sdkAnalyzerRequest));
    Check(sdkAnalyzerRead.Status == "Refused" && sdkAnalyzerRead.Code == "CWHLS1017",
        $"request {Schema} must refuse an SDK diagnostic analyzer node without outputs or zero-output observation even when legacy graph rules otherwise admit it: {sdkAnalyzerRead.Status} {sdkAnalyzerRead.Code} {sdkAnalyzerRead.Message}");
}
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
var legacyGeneratorGraphSnapshot = graphWithNodeInputsSnapshot with
{
    NullableMode = null,
    ImplicitUsingsMode = null,
    LanguageVersion = null,
        OutputType = null,
    ProjectReferences = [generatorLeafNode with
    {
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null
    }]
};
CSharpHlsProjectCaptureResultV1 generatorGraphCapture = graphWithInputsCapture with
{
    SchemaVersion = CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile,
    GraphRoot = null,
    UseSdkRoslynForCompanion = null,
    Snapshot = legacyGeneratorGraphSnapshot
};
generatorLeafNode = generatorGraphCapture.Snapshot.ProjectReferences!.Single();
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
        nestedGeneratorCapture, generatorHostPins, generatorLeafNode.ProjectId, out string frozenNestedInputSha256);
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
Check(frozenNestedInputSha256 == nestedInputSnapshotDigest,
    "generator-request must emit the owning compilation graph digest even when child references are flattened into sandbox metadata");
CSharpHlsGeneratedSourceManifestV1 nestedManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    frozenNestedInputSha256, nonLeafGeneratorRequest, [leafSandboxOutput]);
CSharpHlsSnapshotV1 attachedNestedGraph = nestedManifest.AttachToProjectNode(
    nestedGeneratorCapture.Snapshot, nestedTarget.ProjectId, hlsToolchain, nonLeafGeneratorRequest);
Check(attachedNestedGraph.ProjectReferences!.Single().GeneratedSources?.Single().InputSnapshotSha256 == nestedInputSnapshotDigest,
    "per-node attachment must verify the same emitted dependency graph digest used by a non-leaf generator request");

// The root compilation may itself contain analyzers while also referencing source projects.
// Freeze those emitted project images in the observer request and bind the same graph digest
// when generated output is attached to the root capture.
CSharpHlsProjectCaptureResultV1 rootGeneratorGraphCapture = generatorGraphCapture with
{
    Snapshot = generatorGraphCapture.Snapshot with
    {
        GeneratorInputs = perNodeGeneratorInputs,
        ProjectReferences = [generatorGraphCapture.Snapshot.ProjectReferences!.Single() with
            { GeneratorInputs = nonGeneratorChildInputs }]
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
    Snapshot = combinedRootAttachedSnapshot with
    {
        SourceRoot = graphWithNodeInputsSnapshot.SourceRoot,
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
        ProjectReferences = combinedRootAttachedSnapshot.ProjectReferences!.Select(node => node with
        {
            NullableMode = null,
            ImplicitUsingsMode = null,
            LanguageVersion = null,
            OutputType = null
        }).ToArray()
    },
    Companion = new(Sha(attachedGraphCompanionBytes), Convert.ToBase64String(attachedGraphCompanionBytes))
});
CSharpHlsRequestResultV2 attachedGraphRequestRead = CSharpHlsRequestReaderV2.Read(
    attachedGraphRequestBytes, Sha(attachedGraphRequestBytes));
Check(attachedGraphRequestRead.Status == "Ready" && attachedGraphRequestRead.SnapshotDigest == attachedGraphDigest &&
      attachedGraphRequestRead.Inputs?.CompileProjectGraph().Nodes.Count == 2,
    $"request v7 must admit a leaf generated-source lineage after node attachment: status={attachedGraphRequestRead.Status}, code={attachedGraphRequestRead.Code}, message={attachedGraphRequestRead.Message}; primary={combinedRootAttachedSnapshot.PrimarySourcePath}; sources={string.Join(",", combinedRootAttachedSnapshot.Sources.Select(source => source.Path))}");

foreach ((string Label, IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> Nodes) malformedGraph in new[]
         {
             ("null-node", (IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>)[null!]),
             ("null-child-collection", (IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>)[
                 combinedRootAttachedSnapshot.ProjectReferences!.Single() with { ProjectReferences = null! }])
         })
{
    CSharpHlsRequestV2 malformedGraphRequest = graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectNodeGeneratorInputs,
        Snapshot = graphWithNodeInputsSnapshot with { ProjectReferences = malformedGraph.Nodes }
    };
    byte[] malformedGraphRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(malformedGraphRequest);
    CSharpHlsRequestResultV2 malformedGraphRead = CSharpHlsRequestReaderV2.Read(
        malformedGraphRequestBytes, Sha(malformedGraphRequestBytes));
    Check(malformedGraphRead.Status == "Refused" && malformedGraphRead.Code == "CWHLS1002",
        $"request reader must return a structured refusal for malformed ProjectReference graph {malformedGraph.Label}: {malformedGraphRead.Code} {malformedGraphRead.Message}");
}

byte[] SerializeAnalyzerLineageMutation(CSharpHlsSnapshotV1 mutatedSnapshot, string mutatedSnapshotDigest)
{
    CSharpHlsProjectNodeSnapshotV1[] wireNodes = mutatedSnapshot.ProjectReferences!.Select(node => node with
    {
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null
    }).ToArray();
    CSharpHlsSnapshotV1 wireSnapshot = mutatedSnapshot with
    {
        SourceRoot = graphWithNodeInputsSnapshot.SourceRoot,
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
        ProjectReferences = wireNodes
    };
    byte[] captureBytes = JsonSerializer.SerializeToUtf8Bytes(
        combinedRootAttachedCapture with { Snapshot = wireSnapshot }, canonicalCaptureJson);
    CSharpHlsCompanionSetV1 reboundSet = CSharpHlsCompanionSchemas.Parse(attachedGraphCompanionBytes) with
    {
        SnapshotSha256 = mutatedSnapshotDigest
    };
    byte[] reboundCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(reboundSet);
    byte[] requestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(graphRequest with
    {
        SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity,
        Snapshot = wireSnapshot,
        CaptureSha256 = Sha(captureBytes),
        Companion = new(Sha(reboundCompanionBytes), Convert.ToBase64String(reboundCompanionBytes))
    });
    return requestBytes;
}

var rootAnalyzerMismatchSnapshot = combinedRootAttachedSnapshot with
{
    GeneratedSources = [combinedRootAttachedSnapshot.GeneratedSources!.Single() with
    {
        AnalyzerPath = "analyzers/project/not-the-captured-root-analyzer.dll"
    }]
};
PinnedRoslynGeneratedSourceV1 rootAnalyzerMismatchRow = combinedRootGeneratedRows.Single() with
{
    AnalyzerPath = "analyzers/project/not-the-captured-root-analyzer.dll"
};
PinnedRoslynCandidateInputs rootAnalyzerMismatchInputs = new(
    combinedRootAttachedSnapshot.PrimarySourcePath, combinedRootAttachedSnapshot.AssemblyName,
    combinedRootAttachedSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.Defines, "Debug", combinedRootAttachedSnapshot.TargetFramework,
    combinedRootAttachedSnapshot.ProjectSha256, combinedRootAttachedSnapshot.Coverage,
    combinedRootAttachedSnapshot.CompileItemMode, [attachedPinnedLeaf], [rootAnalyzerMismatchRow],
    CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
byte[] rootAnalyzerMismatchRequest = SerializeAnalyzerLineageMutation(rootAnalyzerMismatchSnapshot,
    rootAnalyzerMismatchInputs.ComputeInputsDigest(hlsToolchain));
CSharpHlsRequestResultV2 rootAnalyzerMismatchRead = CSharpHlsRequestReaderV2.Read(
    rootAnalyzerMismatchRequest, Sha(rootAnalyzerMismatchRequest));
Check(rootAnalyzerMismatchRead.Status == "Refused" && rootAnalyzerMismatchRead.Code == "CWHLS1017",
    $"request with valid capture/request pins must refuse root generated-source analyzer lineage absent from that node's captured inputs: {rootAnalyzerMismatchRead.Code} {rootAnalyzerMismatchRead.Message}");

CSharpHlsProjectNodeSnapshotV1 attachedLeafSnapshot = combinedRootAttachedSnapshot.ProjectReferences!.Single();
CSharpHlsGeneratedSourceV1 mismatchedLeafOutput = attachedLeafSnapshot.GeneratedSources!.Single() with
{
    AnalyzerPath = "analyzers/project/not-the-captured-leaf-analyzer.dll"
};
CSharpHlsProjectNodeSnapshotV1 leafAnalyzerMismatchSnapshot = attachedLeafSnapshot with
{
    GeneratedSources = [mismatchedLeafOutput]
};
PinnedRoslynGeneratedSourceV1 leafAnalyzerMismatchRow = new(mismatchedLeafOutput.Path,
    mismatchedLeafOutput.HintName, mismatchedLeafOutput.GeneratorTypeIdentity,
    mismatchedLeafOutput.AnalyzerPath, mismatchedLeafOutput.AnalyzerSha256,
    mismatchedLeafOutput.Sha256, mismatchedLeafOutput.InputSnapshotSha256,
    mismatchedLeafOutput.SandboxRequestSha256, mismatchedLeafOutput.Evidence,
    mismatchedLeafOutput.Execution);
PinnedRoslynProjectNodeV1 leafAnalyzerMismatchPinned = new(attachedLeaf.ProjectId, attachedLeaf.AssemblyName,
    attachedLeaf.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    attachedLeaf.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
        Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(), attachedLeaf.Defines,
    projectSha256: attachedLeaf.ProjectSha256, targetFramework: attachedLeaf.TargetFramework,
    configuration: attachedLeaf.Configuration, generatedSources: [leafAnalyzerMismatchRow],
    generatorInputsSha256: leafGeneratorInputsDigest, compileItemMode: attachedLeaf.CompileItemMode);
PinnedRoslynCandidateInputs leafAnalyzerMismatchPreGeneratorInputs = new(
    combinedRootAttachedSnapshot.PrimarySourcePath, combinedRootAttachedSnapshot.AssemblyName,
    combinedRootAttachedSnapshot.Sources.Where(file => !file.Path.StartsWith("generated/", StringComparison.Ordinal))
        .Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.Defines, "Debug", combinedRootAttachedSnapshot.TargetFramework,
    combinedRootAttachedSnapshot.ProjectSha256, combinedRootAttachedSnapshot.Coverage,
    combinedRootAttachedSnapshot.CompileItemMode, [leafAnalyzerMismatchPinned],
    generatorInputsDigest: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
string leafAnalyzerMismatchRootInputDigest = leafAnalyzerMismatchPreGeneratorInputs.ComputeInputsDigest(hlsToolchain);
var reboundRootGeneratedRow = combinedRootAttachedSnapshot.GeneratedSources!.Single() with
{
    InputSnapshotSha256 = leafAnalyzerMismatchRootInputDigest
};
PinnedRoslynGeneratedSourceV1 reboundRootGeneratedPinned = combinedRootGeneratedRows.Single() with
{
    InputSnapshotSha256 = leafAnalyzerMismatchRootInputDigest
};
PinnedRoslynCandidateInputs leafAnalyzerMismatchInputs = new(
    combinedRootAttachedSnapshot.PrimarySourcePath, combinedRootAttachedSnapshot.AssemblyName,
    combinedRootAttachedSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    combinedRootAttachedSnapshot.Defines, "Debug", combinedRootAttachedSnapshot.TargetFramework,
    combinedRootAttachedSnapshot.ProjectSha256, combinedRootAttachedSnapshot.Coverage,
    combinedRootAttachedSnapshot.CompileItemMode, [leafAnalyzerMismatchPinned], [reboundRootGeneratedPinned],
    CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs));
CSharpHlsSnapshotV1 leafAnalyzerMismatchGraph = combinedRootAttachedSnapshot with
{
    GeneratedSources = [reboundRootGeneratedRow],
    ProjectReferences = [leafAnalyzerMismatchSnapshot]
};
byte[] leafAnalyzerMismatchRequest = SerializeAnalyzerLineageMutation(leafAnalyzerMismatchGraph,
    leafAnalyzerMismatchInputs.ComputeInputsDigest(hlsToolchain));
CSharpHlsRequestResultV2 leafAnalyzerMismatchRead = CSharpHlsRequestReaderV2.Read(
    leafAnalyzerMismatchRequest, Sha(leafAnalyzerMismatchRequest));
Check(leafAnalyzerMismatchRead.Status == "Refused" && leafAnalyzerMismatchRead.Code == "CWHLS1017",
    $"request with valid capture/request pins must refuse ProjectReference generated-source analyzer lineage absent from that node's captured inputs: {leafAnalyzerMismatchRead.Code} {leafAnalyzerMismatchRead.Message}");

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
    NullableMode = null,
    ImplicitUsingsMode = null,
    LanguageVersion = null,
        OutputType = null,
    GeneratedSources = [],
    GeneratorInputs = perNodeGeneratorInputs,
    ProjectReferences = [zeroObservedLeaf with
    {
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null
    }]
};
var zeroObservedRootCapture = generatorGraphCapture with { Snapshot = zeroObservedGraphSnapshot };
RoslynGeneratorSandboxRequest zeroObservedRootRequest =
    CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(zeroObservedRootCapture, generatorHostPins,
        out string zeroObservedRootInputDigest);
CSharpHlsGeneratedSourceManifestV1 zeroRootManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    zeroObservedRootInputDigest, zeroObservedRootRequest, []);
zeroObservedGraphSnapshot = zeroRootManifest.AttachToSnapshot(zeroObservedGraphSnapshot,
    zeroObservedRootCapture.Configuration, hlsToolchain, zeroObservedRootRequest);
zeroObservedRootCapture = zeroObservedRootCapture with { Snapshot = zeroObservedGraphSnapshot };
string zeroObservedRootGeneratorInputsDigest = CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(perNodeGeneratorInputs);
PinnedRoslynCandidateInputs zeroObservedGraphInputs = new(zeroObservedGraphSnapshot.PrimarySourcePath,
    zeroObservedGraphSnapshot.AssemblyName,
    zeroObservedGraphSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroObservedGraphSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    zeroObservedGraphSnapshot.Defines, "Debug", zeroObservedGraphSnapshot.TargetFramework,
    zeroObservedGraphSnapshot.ProjectSha256, zeroObservedGraphSnapshot.Coverage,
    zeroObservedGraphSnapshot.CompileItemMode, [zeroObservedLeafPinned], [],
    zeroObservedRootGeneratorInputsDigest,
    generatorObservation: new(zeroObservedGraphSnapshot.GeneratorObservation!.InputSnapshotSha256,
        zeroObservedGraphSnapshot.GeneratorObservation.SandboxRequestSha256,
        zeroObservedGraphSnapshot.GeneratorObservation.GeneratedSourceCount,
        zeroObservedGraphSnapshot.GeneratorObservation.Evidence,
        zeroObservedGraphSnapshot.GeneratorObservation.Execution));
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
Check(zeroObservedGraphRead.Status == "Refused" && zeroObservedGraphRead.Code == "CWHLS1017" &&
      zeroObservedGraphRead.Inputs is null,
    $"request v8 must refuse a structural-only zero-output ProjectReference observation: status={zeroObservedGraphRead.Status}, code={zeroObservedGraphRead.Code}, message={zeroObservedGraphRead.Message}");

using (ECDsa graphAttestationKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    string zeroGraphAttestationKeyId = "fixture-project-graph-issuer-v1";
    byte[] zeroRootManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(zeroRootManifest);
    byte[] zeroObservedRootRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(zeroObservedRootRequest);
    RoslynGeneratorExecutionAttestationV1 rootGraphAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        zeroGraphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(), Sha(zeroObservedRootRequestBytes),
        zeroObservedRootInputDigest, zeroRootManifestBytes, 0, zeroObservedRootRequest,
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

    byte[] zeroGraphAttestationPublicKey = Encoding.UTF8.GetBytes(
        graphAttestationKey.ExportSubjectPublicKeyInfoPem());
    var zeroGraphTrust = new CSharpHlsGeneratorAttestationTrustV1(zeroGraphAttestationKeyId,
        zeroGraphAttestationPublicKey, Sha(zeroGraphAttestationPublicKey));

    // Keep the older v9 wire fixture above unchanged. Factory admission uses a separate modern
    // capture whose compiler profile is populated before observer requests and signatures are made.
    CSharpHlsProjectNodeSnapshotV1 modernZeroLeafBase = generatorLeafNode with
    {
        GeneratedSources = [],
        GeneratorObservation = null,
        GeneratorAttestation = null,
        NullableMode = graphWithNodeInputsChild.NullableMode,
        ImplicitUsingsMode = graphWithNodeInputsChild.ImplicitUsingsMode,
        LanguageVersion = graphWithNodeInputsChild.LanguageVersion,
        OutputType = graphWithNodeInputsChild.OutputType
    };
    CSharpHlsSnapshotV1 modernZeroGraphBase = graphWithNodeInputsSnapshot with
    {
        GeneratorInputs = perNodeGeneratorInputs,
        GeneratedSources = [],
        GeneratorObservation = null,
        GeneratorAttestation = null,
        NullableMode = graphWithNodeInputsSnapshot.NullableMode,
        ImplicitUsingsMode = graphWithNodeInputsSnapshot.ImplicitUsingsMode,
        LanguageVersion = graphWithNodeInputsSnapshot.LanguageVersion,
        OutputType = graphWithNodeInputsSnapshot.OutputType,
        ProjectReferences = [modernZeroLeafBase]
    };
    CSharpHlsProjectCaptureResultV1 modernZeroGraphCapture = generatorGraphCapture with
    {
        SchemaVersion = CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType,
        Snapshot = modernZeroGraphBase
    };
    RoslynGeneratorSandboxRequest modernZeroLeafObserverRequest =
        CSharpHlsProjectGeneratorSandboxRequestFactoryV1.CreateForProjectNode(
            modernZeroGraphCapture,
            generatorHostPins, modernZeroLeafBase.ProjectId, out string modernZeroLeafInputDigest);
    CSharpHlsGeneratedSourceManifestV1 modernZeroLeafManifest = CSharpHlsGeneratedSourceManifestV1.Create(
        modernZeroLeafInputDigest, modernZeroLeafObserverRequest, []);
    byte[] modernZeroLeafManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(modernZeroLeafManifest);
    byte[] modernZeroLeafObserverRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(
        modernZeroLeafObserverRequest);
    RoslynGeneratorExecutionAttestationV1 modernZeroLeafAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        zeroGraphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(),
        Sha(modernZeroLeafObserverRequestBytes), modernZeroLeafInputDigest, modernZeroLeafManifestBytes, 0,
        modernZeroLeafObserverRequest, SandboxReceipt(modernZeroLeafObserverRequest), DateTimeOffset.UtcNow);
    CSharpHlsSnapshotV1 modernZeroLeafAttachedSnapshot = modernZeroLeafManifest.AttachToProjectNode(
        modernZeroGraphBase, modernZeroLeafBase.ProjectId, hlsToolchain, modernZeroLeafObserverRequest,
        modernZeroLeafAttestation);
    CSharpHlsProjectCaptureResultV1 modernZeroLeafAttachedCapture = modernZeroGraphCapture with
    {
        Snapshot = modernZeroLeafAttachedSnapshot
    };
    RoslynGeneratorSandboxRequest modernZeroRootObserverRequest =
        CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(modernZeroLeafAttachedCapture,
            generatorHostPins, out string modernZeroRootInputDigest);
    CSharpHlsGeneratedSourceManifestV1 modernZeroRootManifest = CSharpHlsGeneratedSourceManifestV1.Create(
        modernZeroRootInputDigest, modernZeroRootObserverRequest, []);
    byte[] modernZeroRootManifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(modernZeroRootManifest);
    byte[] modernZeroRootObserverRequestBytes = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(
        modernZeroRootObserverRequest);
    RoslynGeneratorExecutionAttestationV1 modernZeroRootAttestation = RoslynGeneratorExecutionAttestationV1Codec.Sign(
        zeroGraphAttestationKeyId, graphAttestationKey.ExportPkcs8PrivateKeyPem(),
        Sha(modernZeroRootObserverRequestBytes), modernZeroRootInputDigest, modernZeroRootManifestBytes, 0,
        modernZeroRootObserverRequest, SandboxReceipt(modernZeroRootObserverRequest), DateTimeOffset.UtcNow);
    CSharpHlsSnapshotV1 modernZeroObservedGraphSnapshot = modernZeroRootManifest.AttachToSnapshot(
        modernZeroLeafAttachedSnapshot, modernZeroGraphCapture.Configuration, hlsToolchain,
        modernZeroRootObserverRequest, modernZeroRootAttestation);
    CSharpHlsProjectNodeSnapshotV1 modernZeroObservedLeaf = modernZeroObservedGraphSnapshot.ProjectReferences!.Single();
    CSharpHlsSnapshotV1 signedZeroGraphSnapshot = modernZeroObservedGraphSnapshot with
    {
        GeneratorAttestation = modernZeroRootAttestation,
        ProjectReferences = [modernZeroObservedLeaf with { GeneratorAttestation = modernZeroLeafAttestation }]
    };
    CSharpHlsProjectCaptureResultV1 signedZeroGraphCapture = modernZeroGraphCapture with
    {
        Snapshot = signedZeroGraphSnapshot
    };
    byte[] signedZeroGraphCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(signedZeroGraphCapture,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
    PinnedRoslynProjectNodeV1 modernZeroLeafPinned = new(modernZeroObservedLeaf.ProjectId,
        modernZeroObservedLeaf.AssemblyName,
        modernZeroObservedLeaf.Sources.Select(file => new PinnedRoslynProjectFileV1(file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        modernZeroObservedLeaf.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(), modernZeroObservedLeaf.Defines,
        projectSha256: modernZeroObservedLeaf.ProjectSha256,
        targetFramework: modernZeroObservedLeaf.TargetFramework, configuration: modernZeroObservedLeaf.Configuration,
        generatorInputsSha256: CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(modernZeroObservedLeaf.GeneratorInputs!),
        compileItemMode: modernZeroObservedLeaf.CompileItemMode,
        generatorObservation: new(modernZeroObservedLeaf.GeneratorObservation!.InputSnapshotSha256,
            modernZeroObservedLeaf.GeneratorObservation.SandboxRequestSha256,
            modernZeroObservedLeaf.GeneratorObservation.GeneratedSourceCount,
            modernZeroObservedLeaf.GeneratorObservation.Evidence, modernZeroObservedLeaf.GeneratorObservation.Execution),
        nullableMode: modernZeroObservedLeaf.NullableMode!, implicitUsingsMode: modernZeroObservedLeaf.ImplicitUsingsMode!,
        languageVersion: modernZeroObservedLeaf.LanguageVersion, outputType: modernZeroObservedLeaf.OutputType);
    PinnedRoslynCandidateInputs modernZeroGraphInputs = new(modernZeroObservedGraphSnapshot.PrimarySourcePath,
        modernZeroObservedGraphSnapshot.AssemblyName,
        modernZeroObservedGraphSnapshot.Sources.Select(file => (file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
        modernZeroObservedGraphSnapshot.MetadataReferences.Select(file => (file.Path,
            Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(), modernZeroObservedGraphSnapshot.Defines,
        modernZeroGraphCapture.Configuration, modernZeroObservedGraphSnapshot.TargetFramework,
        modernZeroObservedGraphSnapshot.ProjectSha256, modernZeroObservedGraphSnapshot.Coverage,
        modernZeroObservedGraphSnapshot.CompileItemMode, [modernZeroLeafPinned], [],
        CSharpHlsRequestReaderV2.ValidateGeneratorInputsV2(modernZeroObservedGraphSnapshot.GeneratorInputs!),
        new(modernZeroObservedGraphSnapshot.GeneratorObservation!.InputSnapshotSha256,
            modernZeroObservedGraphSnapshot.GeneratorObservation.SandboxRequestSha256,
            modernZeroObservedGraphSnapshot.GeneratorObservation.GeneratedSourceCount,
            modernZeroObservedGraphSnapshot.GeneratorObservation.Evidence,
            modernZeroObservedGraphSnapshot.GeneratorObservation.Execution),
        modernZeroObservedGraphSnapshot.NullableMode!, modernZeroObservedGraphSnapshot.ImplicitUsingsMode!,
        modernZeroObservedGraphSnapshot.LanguageVersion, modernZeroObservedGraphSnapshot.OutputType);
    byte[] modernZeroGraphCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(graphCompanionSet with
    {
        SnapshotSha256 = modernZeroGraphInputs.ComputeInputsDigest(hlsToolchain)
    });
    var zeroGraphSemanticContext = new CSharpHlsSemanticRequestContextV1(
        CSharpHlsSemanticRequestFactoryV1.ContextSchema, graphRequest.ProfileId,
        signedZeroGraphCapture.Configuration, graphRequest.Root, graphRequest.Intent,
        graphRequest.Target, graphRequest.Toolchain, graphRequest.SourceIdentity,
        Sha(modernZeroGraphCompanionBytes), modernZeroGraphCompanionBytes);
    zeroGraphTrust = zeroGraphTrust with
    {
        PinnedSandboxRequests = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase)
        {
            [Sha(modernZeroRootObserverRequestBytes)] = modernZeroRootObserverRequestBytes,
            [Sha(modernZeroLeafObserverRequestBytes)] = modernZeroLeafObserverRequestBytes
        }
    };
    byte[] zeroGraphInventory = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.csharp-hls-generator-request-pins/v1",
        requests = zeroGraphTrust.PinnedSandboxRequests.Select(pair => new
        {
            sha256 = pair.Key, base64 = Convert.ToBase64String(pair.Value.Span)
        })
    });
    string zeroGraphInventoryPath = Path.Combine(projectRoot, "semantic-zero-generator-pins.json");
    await File.WriteAllBytesAsync(zeroGraphInventoryPath, zeroGraphInventory);
    CSharpHlsSemanticRequestFactoryResultV1 trustedZeroGraphFactory =
        CSharpHlsSemanticRequestFactoryV1.Create(signedZeroGraphCaptureBytes,
            Sha(signedZeroGraphCaptureBytes), zeroGraphSemanticContext, zeroGraphTrust);
    CSharpHlsRequestResultV2? trustedZeroGraphRequest = trustedZeroGraphFactory.RequestBytes is null ? null :
        CSharpHlsRequestReaderV2.Read(trustedZeroGraphFactory.RequestBytes, trustedZeroGraphFactory.RequestSha256!);
    Check(trustedZeroGraphFactory.Status == "Ready" && trustedZeroGraphFactory.RequestBytes is not null &&
          trustedZeroGraphRequest?.Status == "Ready" &&
          trustedZeroGraphRequest.Request?.Snapshot.GeneratorAttestation == modernZeroRootAttestation &&
          trustedZeroGraphRequest.Request.Snapshot.ProjectReferences?.Single().GeneratorAttestation == modernZeroLeafAttestation &&
          trustedZeroGraphRequest.Request.Snapshot.GeneratorObservation == signedZeroGraphSnapshot.GeneratorObservation &&
          trustedZeroGraphRequest.Request.Snapshot.GeneratorObservation is
              { Evidence: "StructuralOnly", Execution: "NotEstablished" } &&
          trustedZeroGraphRequest.Request.Snapshot.ProjectReferences?.Single().GeneratorObservation ==
              modernZeroObservedLeaf.GeneratorObservation &&
          trustedZeroGraphRequest.Request.Snapshot.ProjectReferences?.Single().GeneratorObservation is
              { Evidence: "StructuralOnly", Execution: "NotEstablished" },
        $"semantic factory must admit trusted signed zero-output attestations for the root and ProjectReference nodes: {trustedZeroGraphFactory.Code} {trustedZeroGraphFactory.Message}");

    CSharpHlsSemanticRequestFactoryResultV1 missingZeroGraphTrustFactory =
        CSharpHlsSemanticRequestFactoryV1.Create(signedZeroGraphCaptureBytes,
            Sha(signedZeroGraphCaptureBytes), zeroGraphSemanticContext);
    Check(missingZeroGraphTrustFactory.Status == "Refused" && missingZeroGraphTrustFactory.Code == "CWHLS1017" &&
          missingZeroGraphTrustFactory.RequestBytes is null,
        "semantic factory must keep signed zero-output evidence refused when no trust key is supplied");

    static RoslynGeneratorExecutionAttestationV1 CorruptZeroSignature(
        RoslynGeneratorExecutionAttestationV1 attestation)
    {
        byte[] signature = Convert.FromBase64String(attestation.SignatureBase64);
        signature[0] ^= 0x01;
        return attestation with { SignatureBase64 = Convert.ToBase64String(signature) };
    }
    CSharpHlsProjectCaptureResultV1 forgedRootZeroCapture = signedZeroGraphCapture with
    {
        Snapshot = signedZeroGraphSnapshot with
        { GeneratorAttestation = CorruptZeroSignature(modernZeroRootAttestation) }
    };
    byte[] forgedRootZeroCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(forgedRootZeroCapture,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
    CSharpHlsSemanticRequestFactoryResultV1 forgedRootZeroFactory =
        CSharpHlsSemanticRequestFactoryV1.Create(forgedRootZeroCaptureBytes,
            Sha(forgedRootZeroCaptureBytes), zeroGraphSemanticContext, zeroGraphTrust);
    Check(forgedRootZeroFactory.Status == "Refused" && forgedRootZeroFactory.Code == "CWHLS1017" &&
          forgedRootZeroFactory.RequestBytes is null,
        "semantic factory must reject a forged zero-output root attestation with CWHLS1017");
    CSharpHlsProjectCaptureResultV1 forgedLeafZeroCapture = signedZeroGraphCapture with
    {
        Snapshot = signedZeroGraphSnapshot with
        {
            ProjectReferences = [modernZeroObservedLeaf with
            { GeneratorAttestation = CorruptZeroSignature(modernZeroLeafAttestation) }]
        }
    };
    byte[] forgedLeafZeroCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(forgedLeafZeroCapture,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
    CSharpHlsSemanticRequestFactoryResultV1 forgedLeafZeroFactory =
        CSharpHlsSemanticRequestFactoryV1.Create(forgedLeafZeroCaptureBytes,
            Sha(forgedLeafZeroCaptureBytes), zeroGraphSemanticContext, zeroGraphTrust);
    Check(forgedLeafZeroFactory.Status == "Refused" && forgedLeafZeroFactory.Code == "CWHLS1017" &&
          forgedLeafZeroFactory.RequestBytes is null,
        "semantic factory must reject a forged zero-output ProjectReference attestation with CWHLS1017");

    string trustedZeroCapturePath = Path.Combine(projectRoot, "semantic-zero-trusted-capture.json");
    string trustedZeroContextPath = Path.Combine(projectRoot, "semantic-zero-trusted-context.json");
    string trustedZeroPublicKeyPath = Path.Combine(projectRoot, "semantic-zero-trusted-public.pem");
    await File.WriteAllBytesAsync(trustedZeroCapturePath, signedZeroGraphCaptureBytes);
    await File.WriteAllBytesAsync(trustedZeroContextPath, JsonSerializer.SerializeToUtf8Bytes(
        zeroGraphSemanticContext, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    await File.WriteAllBytesAsync(trustedZeroPublicKeyPath, zeroGraphAttestationPublicKey);
    string trustedZeroCliOutputPath = Path.Combine(projectRoot, "semantic-zero-trusted-request.json");
    TextWriter trustedZeroCliOutOriginal = Console.Out;
    using var trustedZeroCliOut = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int trustedZeroCliExit;
    try
    {
        Console.SetOut(trustedZeroCliOut);
        trustedZeroCliExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
            "--capture", trustedZeroCapturePath, "--capture-sha256", Sha(signedZeroGraphCaptureBytes),
            "--context", trustedZeroContextPath, "--output", trustedZeroCliOutputPath,
            "--generator-attestation-public-key", trustedZeroPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(zeroGraphAttestationPublicKey),
            "--generator-attestation-key-id", zeroGraphAttestationKeyId,
            "--generator-request-pins", zeroGraphInventoryPath, "--generator-request-pins-sha256", Sha(zeroGraphInventory)]);
    }
    finally { Console.SetOut(trustedZeroCliOutOriginal); }
    Check(trustedZeroCliExit == 0 && File.Exists(trustedZeroCliOutputPath) &&
          Sha(await File.ReadAllBytesAsync(trustedZeroCliOutputPath)) == trustedZeroGraphFactory.RequestSha256,
        "request-from-capture CLI must pass the pinned trust key through for a valid root+ProjectReference zero-output request");

    string missingTrustCliOutputPath = Path.Combine(projectRoot, "semantic-zero-missing-trust-request.json");
    TextWriter missingTrustCliErrorOriginal = Console.Error;
    using var missingTrustCliError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int missingTrustCliExit;
    try
    {
        Console.SetError(missingTrustCliError);
        missingTrustCliExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
            "--capture", trustedZeroCapturePath, "--capture-sha256", Sha(signedZeroGraphCaptureBytes),
            "--context", trustedZeroContextPath, "--output", missingTrustCliOutputPath]);
    }
    finally { Console.SetError(missingTrustCliErrorOriginal); }
    Check(missingTrustCliExit == 2 && !File.Exists(missingTrustCliOutputPath) &&
          missingTrustCliError.ToString().Contains("CWHLS1017", StringComparison.Ordinal),
        "request-from-capture CLI must refuse zero-output analyzer inputs when the trust key is missing");

    string forgedTrustCliOutputPath = Path.Combine(projectRoot, "semantic-zero-forged-trust-request.json");
    await File.WriteAllBytesAsync(trustedZeroCapturePath, forgedLeafZeroCaptureBytes);
    TextWriter forgedTrustCliErrorOriginal = Console.Error;
    using var forgedTrustCliError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int forgedTrustCliExit;
    try
    {
        Console.SetError(forgedTrustCliError);
        forgedTrustCliExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
            "--capture", trustedZeroCapturePath, "--capture-sha256", Sha(forgedLeafZeroCaptureBytes),
            "--context", trustedZeroContextPath, "--output", forgedTrustCliOutputPath,
            "--generator-attestation-public-key", trustedZeroPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(zeroGraphAttestationPublicKey),
            "--generator-attestation-key-id", zeroGraphAttestationKeyId,
            "--generator-request-pins", zeroGraphInventoryPath, "--generator-request-pins-sha256", Sha(zeroGraphInventory)]);
    }
    finally { Console.SetError(forgedTrustCliErrorOriginal); }
    Check(forgedTrustCliExit == 2 && !File.Exists(forgedTrustCliOutputPath) &&
          forgedTrustCliError.ToString().Contains("CWHLS1017", StringComparison.Ordinal),
        "request-from-capture CLI must refuse a forged zero-output ProjectReference signature with CWHLS1017");

    CSharpHlsRequestV2 trustedZeroRequest = trustedZeroGraphRequest!.Request!;
    CSharpHlsRequestV2 forgedProducerZeroRequest = trustedZeroRequest with
    {
        Snapshot = trustedZeroRequest.Snapshot with
        {
            ProjectReferences = [trustedZeroRequest.Snapshot.ProjectReferences!.Single() with
            {
                GeneratorAttestation = CorruptZeroSignature(
                    trustedZeroRequest.Snapshot.ProjectReferences.Single().GeneratorAttestation!)
            }]
        }
    };
    byte[] forgedProducerZeroRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(forgedProducerZeroRequest);
    CSharpHlsRequestResultV2 forgedProducerZeroParsed = CSharpHlsRequestReaderV2.Read(
        forgedProducerZeroRequestBytes, Sha(forgedProducerZeroRequestBytes));
    Check(forgedProducerZeroParsed.Status == "Ready" && forgedProducerZeroParsed.Request is not null,
        "request reader Ready must be understood as structural validation, not a cryptographic trust decision");

    string missingProducerZeroRequestPath = Path.Combine(projectRoot, "producer-zero-missing-attestation-key-request.json");
    string missingProducerZeroWorkspace = Path.Combine(projectRoot, "producer-zero-missing-attestation-key-workspace");
    Directory.CreateDirectory(missingProducerZeroWorkspace);
    await File.WriteAllBytesAsync(missingProducerZeroRequestPath, trustedZeroGraphFactory.RequestBytes!);
    TextWriter missingProducerZeroErrorOriginal = Console.Error;
    using var missingProducerZeroError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int missingProducerZeroExit;
    try
    {
        Console.SetError(missingProducerZeroError);
        missingProducerZeroExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce",
            "--request", missingProducerZeroRequestPath,
            "--request-sha256", Sha(trustedZeroGraphFactory.RequestBytes!),
            "--workspace", missingProducerZeroWorkspace,
            "--producer-image-sha256", new string('a', 64),
            "--producer-source-snapshot-sha256", new string('b', 64)]);
    }
    finally { Console.SetError(missingProducerZeroErrorOriginal); }
    Check(missingProducerZeroExit == 2 &&
          missingProducerZeroError.ToString().Contains("CWHLS1017", StringComparison.Ordinal) &&
          !File.Exists(Path.Combine(missingProducerZeroWorkspace, "studio.project.json")) &&
          !Directory.EnumerateFileSystemEntries(missingProducerZeroWorkspace, "*", SearchOption.AllDirectories).Any(),
        "producer must refuse trusted zero-output lineage when pinned generator trust-key options are omitted");

    string forgedProducerZeroRequestPath = Path.Combine(projectRoot, "producer-zero-forged-attestation-request.json");
    string forgedProducerZeroWorkspace = Path.Combine(projectRoot, "producer-zero-forged-attestation-workspace");
    Directory.CreateDirectory(forgedProducerZeroWorkspace);
    await File.WriteAllBytesAsync(forgedProducerZeroRequestPath, forgedProducerZeroRequestBytes);
    TextWriter forgedProducerZeroErrorOriginal = Console.Error;
    using var forgedProducerZeroError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    int forgedProducerZeroExit;
    try
    {
        Console.SetError(forgedProducerZeroError);
        forgedProducerZeroExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "produce",
            "--request", forgedProducerZeroRequestPath,
            "--request-sha256", Sha(forgedProducerZeroRequestBytes),
            "--workspace", forgedProducerZeroWorkspace,
            "--producer-image-sha256", new string('a', 64),
            "--producer-source-snapshot-sha256", new string('b', 64),
            "--generator-attestation-public-key", trustedZeroPublicKeyPath,
            "--generator-attestation-public-key-sha256", Sha(zeroGraphAttestationPublicKey),
            "--generator-attestation-key-id", zeroGraphAttestationKeyId,
            "--generator-request-pins", zeroGraphInventoryPath, "--generator-request-pins-sha256", Sha(zeroGraphInventory)]);
    }
    finally { Console.SetError(forgedProducerZeroErrorOriginal); }
    Check(forgedProducerZeroExit == 2 &&
          forgedProducerZeroError.ToString().Contains("CWHLS1017", StringComparison.Ordinal) &&
          forgedProducerZeroError.ToString().Contains("generator signature, key pin", StringComparison.Ordinal) &&
          !File.Exists(Path.Combine(forgedProducerZeroWorkspace, "studio.project.json")) &&
          !Directory.EnumerateFileSystemEntries(forgedProducerZeroWorkspace, "*", SearchOption.AllDirectories).Any(),
        "producer must reject a structurally valid but forged zero-output signature before publication with CWHLS1017");
}
var semanticFactorySnapshot = graphWithNodeInputsSnapshot with
{
    GeneratorInputs = null,
    GeneratedSources = null,
    GeneratorObservation = null,
    NullableMode = null,
    ImplicitUsingsMode = null,
    LanguageVersion = null,
        OutputType = null,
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
var malformedV10NullGraphCapture = netstandardGraphCapture with
{
    Snapshot = netstandardGraphCapture.Snapshot with
    {
        ProjectReferences = [netstandardChildNode with { ProjectReferences = null! }]
    }
};
byte[] malformedV10NullGraphCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(malformedV10NullGraphCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
byte[] semanticFactoryContextBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticRequestFactoryResultV1 malformedV10NullGraphRequest =
    CSharpHlsSemanticRequestFactoryV1.Create(malformedV10NullGraphCaptureBytes,
        Sha(malformedV10NullGraphCaptureBytes), semanticFactoryContext);
CSharpHlsSemanticContextBindingResultV1 malformedV10NullGraphBinding =
    CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(malformedV10NullGraphCaptureBytes,
        Sha(malformedV10NullGraphCaptureBytes), semanticFactoryContextBytes);
Check(malformedV10NullGraphRequest.Status == "Refused" && malformedV10NullGraphRequest.Code == "CWHLS1002" &&
      malformedV10NullGraphRequest.RequestBytes is null && malformedV10NullGraphBinding.Status == "Refused" &&
      malformedV10NullGraphBinding.Code == "CWHLS1002" && malformedV10NullGraphBinding.ContextBytes is null,
    "capture v10 with an explicit null ProjectReferences collection on a netstandard node must fail closed in both semantic factory entry points");
CSharpHlsSemanticRequestFactoryResultV1 semanticFactoryResult = CSharpHlsSemanticRequestFactoryV1.Create(
    semanticFactoryCaptureBytes, Sha(semanticFactoryCaptureBytes), semanticFactoryContext);
Check(semanticFactoryResult.Status == "Ready" && semanticFactoryResult.RequestBytes is not null &&
      semanticFactoryResult.RequestSha256 == Sha(semanticFactoryResult.RequestBytes) &&
      CSharpHlsRequestReaderV2.Read(semanticFactoryResult.RequestBytes, semanticFactoryResult.RequestSha256).Status == "Ready",
    $"Core semantic request factory must preserve a pinned capture and emit canonical request bytes: {semanticFactoryResult.Code} {semanticFactoryResult.Message}");
byte[] mutableCaptureInput = new byte[semanticFactoryCaptureBytes.Length + 64 * 1024];
semanticFactoryCaptureBytes.CopyTo(mutableCaptureInput, 0);
Array.Fill(mutableCaptureInput, (byte)' ', semanticFactoryCaptureBytes.Length,
    mutableCaptureInput.Length - semanticFactoryCaptureBytes.Length);
string frozenCaptureSha256 = Sha(mutableCaptureInput);
byte[] frozenCaptureSnapshot = CSharpHlsSemanticRequestFactoryV1.SnapshotCaptureBytes(mutableCaptureInput);
string[] mutableRootParameterTypes = semanticFactoryContext.Root.ParameterTypes.ToArray();
string[] originalRootParameterTypes = [.. mutableRootParameterTypes];
byte[] mutableCompanionInput = semanticFactoryContext.CompanionBytes.ToArray();
CSharpHlsSemanticRequestContextV1 mutableContextInput = semanticFactoryContext with
{
    Root = semanticFactoryContext.Root with { ParameterTypes = mutableRootParameterTypes },
    CompanionBytes = mutableCompanionInput
};
CSharpHlsSemanticRequestContextV1 frozenContextSnapshot =
    CSharpHlsSemanticRequestFactoryV1.SnapshotContext(mutableContextInput);
mutableCaptureInput[^1] = (byte)'\t';
mutableRootParameterTypes[0] = "mutated-after-snapshot";
mutableCompanionInput[0] ^= 0x01;
CSharpHlsSemanticRequestFactoryResultV1 frozenInputResult =
    CSharpHlsSemanticRequestFactoryV1.CreateFromCaptureSnapshot(
        frozenCaptureSnapshot, frozenCaptureSha256, frozenContextSnapshot);
CSharpHlsRequestResultV2 frozenInputRequest = frozenInputResult.RequestBytes is null
    ? new("Refused", frozenInputResult.Code, frozenInputResult.Message)
    : CSharpHlsRequestReaderV2.Read(frozenInputResult.RequestBytes, frozenInputResult.RequestSha256!);
Check(mutableCaptureInput[^1] != frozenCaptureSnapshot[^1] &&
      mutableRootParameterTypes[0] != frozenContextSnapshot.Root.ParameterTypes[0] &&
      mutableCompanionInput[0] != frozenContextSnapshot.CompanionBytes[0] &&
      frozenInputResult.Status == "Ready" && frozenInputRequest.Status == "Ready" &&
      frozenInputRequest.Request?.CaptureSha256 == frozenCaptureSha256 &&
      frozenInputRequest.Request?.Root.ParameterTypes.SequenceEqual(originalRootParameterTypes) == true,
    "semantic request factory must use frozen capture bytes and root parameter arrays after caller buffers are mutated");
CSharpHlsSemanticRequestFactoryResultV1 oversizedRootParameterResult = CSharpHlsSemanticRequestFactoryV1.Create(
    semanticFactoryCaptureBytes, Sha(semanticFactoryCaptureBytes), semanticFactoryContext with
    {
        Root = semanticFactoryContext.Root with { ParameterTypes = Enumerable.Repeat("int", 17).ToArray() }
    });
Check(oversizedRootParameterResult.Status == "Refused" && oversizedRootParameterResult.Code == "CWHLS1002" &&
      oversizedRootParameterResult.RequestBytes is null,
    "semantic request context snapshot must refuse a root parameter list above the request's 16-entry bound before cloning it");
byte[] otherSdkCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(
    semanticFactoryCapture with { SdkVersion = "11.0.999" },
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticRequestFactoryResultV1 otherSdkRequest = CSharpHlsSemanticRequestFactoryV1.Create(
    otherSdkCaptureBytes, Sha(otherSdkCaptureBytes), semanticFactoryContext);
CSharpHlsSemanticContextBindingResultV1 otherSdkBinding = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    otherSdkCaptureBytes, Sha(otherSdkCaptureBytes), semanticFactoryContextBytes);
Check(otherSdkRequest.Code == "CWHLS1006" && otherSdkRequest.RequestBytes is null &&
      otherSdkBinding.Code == "CWHLS1006" && otherSdkBinding.ContextBytes is null,
    "rebinding the external capture hash must not admit a capture made with a different SDK");
byte[] liveGraphCaptureBytes = await File.ReadAllBytesAsync(projectGraphCapturePath);
CSharpHlsSemanticRequestFactoryResultV1 liveGraphRequest = CSharpHlsSemanticRequestFactoryV1.Create(
    liveGraphCaptureBytes, Sha(liveGraphCaptureBytes), semanticFactoryContext);
Check(liveGraphRequest.Status == "Refused" && liveGraphRequest.Code == "CWHLS1017" &&
      liveGraphRequest.RequestBytes is null,
    $"capture v9 must retain CWHLS1017 until analyzer outputs or a zero-output observation are bound: {liveGraphRequest.Code} {liveGraphRequest.Message}");
byte[] liveNetStandardCaptureBytes = await File.ReadAllBytesAsync(netstandardGraphCapturePath);
byte[] liveNetStandardContextBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticContextBindingResultV1 liveNetStandardBinding = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    liveNetStandardCaptureBytes, Sha(liveNetStandardCaptureBytes), liveNetStandardContextBytes);
CSharpHlsSemanticRequestContextV1? liveNetStandardContext = liveNetStandardBinding.ContextBytes is null ? null :
    JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(liveNetStandardBinding.ContextBytes,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
CSharpHlsSemanticRequestFactoryResultV1 liveNetStandardRequest = liveNetStandardContext is null
    ? new("Refused", liveNetStandardBinding.Code, liveNetStandardBinding.Message)
    : CSharpHlsSemanticRequestFactoryV1.Create(liveNetStandardCaptureBytes,
        Sha(liveNetStandardCaptureBytes), liveNetStandardContext);
Check(liveNetStandardRequest.Status == "Refused" && liveNetStandardRequest.Code == "CWHLS1017" &&
      liveNetStandardRequest.RequestBytes is null,
    $"capture v10 with unobserved analyzer inputs must preserve CWHLS1017 while request v16 shape is tested independently: {liveNetStandardRequest.Code} {liveNetStandardRequest.Message}");
static CSharpHlsProjectNodeSnapshotV1 StripGeneratorInputsForWireFixture(CSharpHlsProjectNodeSnapshotV1 node) => node with
{
    GeneratorInputs = null,
    GeneratedSources = [],
    GeneratorObservation = null,
    GeneratorAttestation = null,
    ProjectReferences = node.ProjectReferences.Select(StripGeneratorInputsForWireFixture).ToArray()
};
CSharpHlsProjectCaptureResultV1 v9WireFixtureCapture = nonEmptyEdgeCapture with
{
    Snapshot = nonEmptyEdgeCapture.Snapshot with
    {
        GeneratorInputs = null,
        GeneratedSources = [],
        GeneratorObservation = null,
        GeneratorAttestation = null,
        ProjectReferences = nonEmptyEdgeCapture.Snapshot.ProjectReferences!.Select(StripGeneratorInputsForWireFixture).ToArray()
    }
};
byte[] v9WireFixtureCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(v9WireFixtureCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
byte[] v9WireFixtureContextBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticContextBindingResultV1 v9WireFixtureBinding = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    v9WireFixtureCaptureBytes, Sha(v9WireFixtureCaptureBytes), v9WireFixtureContextBytes);
CSharpHlsSemanticRequestContextV1? v9WireFixtureBoundContext = v9WireFixtureBinding.ContextBytes is null ? null :
    JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(v9WireFixtureBinding.ContextBytes,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
CSharpHlsSemanticRequestFactoryResultV1 v9WireFixtureRequest = v9WireFixtureBoundContext is null
    ? new("Refused", v9WireFixtureBinding.Code, v9WireFixtureBinding.Message)
    : CSharpHlsSemanticRequestFactoryV1.Create(v9WireFixtureCaptureBytes, Sha(v9WireFixtureCaptureBytes), v9WireFixtureBoundContext);
Check(v9WireFixtureBinding.Status == "Ready" && v9WireFixtureRequest.Status == "Ready" &&
      v9WireFixtureRequest.RequestBytes is not null &&
      CSharpHlsRequestReaderV2.Read(v9WireFixtureRequest.RequestBytes, v9WireFixtureRequest.RequestSha256!).Status == "Ready" &&
      JsonDocument.Parse(v9WireFixtureRequest.RequestBytes).RootElement.GetProperty("schemaVersion").GetString() == CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata,
    $"synthetic capture v9 wire fixture must bind to request v15; live analyzer-bearing capture separately remains CWHLS1017: {v9WireFixtureBinding.Code} {v9WireFixtureRequest.Code} {v9WireFixtureRequest.Message}");
CSharpHlsProjectCaptureResultV1 v11WireFixtureCapture = additionalPropertyCapture with
{
    Snapshot = additionalPropertyCapture.Snapshot with
    {
        GeneratorInputs = null,
        GeneratedSources = [],
        GeneratorObservation = null,
        GeneratorAttestation = null,
        ProjectReferences = additionalPropertyCapture.Snapshot.ProjectReferences!.Select(StripGeneratorInputsForWireFixture).ToArray()
    }
};
byte[] v11WireFixtureCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(v11WireFixtureCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticContextBindingResultV1 v11WireFixtureBinding = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    v11WireFixtureCaptureBytes, Sha(v11WireFixtureCaptureBytes), v9WireFixtureContextBytes);
CSharpHlsSemanticRequestContextV1? v11WireFixtureBoundContext = v11WireFixtureBinding.ContextBytes is null ? null :
    JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(v11WireFixtureBinding.ContextBytes,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
CSharpHlsSemanticRequestFactoryResultV1 v11WireFixtureRequest = v11WireFixtureBoundContext is null
    ? new("Refused", v11WireFixtureBinding.Code, v11WireFixtureBinding.Message)
    : CSharpHlsSemanticRequestFactoryV1.Create(v11WireFixtureCaptureBytes, Sha(v11WireFixtureCaptureBytes), v11WireFixtureBoundContext);
CSharpHlsRequestResultV2 v17WireFixtureRead = v11WireFixtureRequest.RequestBytes is null
    ? new("Refused", v11WireFixtureRequest.Code, v11WireFixtureRequest.Message)
    : CSharpHlsRequestReaderV2.Read(v11WireFixtureRequest.RequestBytes, v11WireFixtureRequest.RequestSha256!);
Check(v11WireFixtureBinding.Status == "Ready" && v11WireFixtureRequest.Status == "Ready" &&
      v17WireFixtureRead.Status == "Ready" && v17WireFixtureRead.Request?.SchemaVersion == CSharpHlsRequestReaderV2.SchemaWithIncomingGlobalProperties &&
      v17WireFixtureRead.Request.Snapshot.ProjectReferences!.Single().GlobalPropertiesToAdd is
          [{ Name: "LangVersion", Value: "13.0" }, { Name: "Nullable", Value: "enable" }],
    $"capture v11 must bind incoming compiler properties into canonical request v17 and retain them after request validation: {v11WireFixtureBinding.Code} {v11WireFixtureRequest.Code} {v17WireFixtureRead.Code}");
CSharpHlsProjectCaptureResultV1 v11GeneratorCapture = v11WireFixtureCapture with
{
    Snapshot = v11WireFixtureCapture.Snapshot with { GeneratorInputs = perNodeGeneratorInputs }
};
JsonSerializerOptions captureJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
byte[] v11GeneratorBytes = JsonSerializer.SerializeToUtf8Bytes(v11GeneratorCapture, captureJson);
CSharpHlsSemanticContextBindingResultV1 unobservedV11 = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    v11GeneratorBytes, Sha(v11GeneratorBytes), semanticFactoryContextBytes);
Check(unobservedV11.Code == "CWHLS1017" && unobservedV11.ContextBytes is null,
    "capture v11 must refuse unobserved root analyzer inputs");
RoslynGeneratorSandboxRequest v11ObservationRequest = CSharpHlsProjectGeneratorSandboxRequestFactoryV1.Create(
    v11GeneratorCapture, generatorHostPins, out string v11PreGeneratorSha256);
CSharpHlsGeneratedSourceManifestV1 v11GeneratedManifest = CSharpHlsGeneratedSourceManifestV1.Create(
    v11PreGeneratorSha256, v11ObservationRequest, [leafSandboxOutput]);
using ECDsa v11SyntheticKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
byte[] v11PublicKey = Encoding.UTF8.GetBytes(v11SyntheticKey.ExportSubjectPublicKeyInfoPem());
byte[] v11RequestDocument = RoslynGeneratorSandboxRequestJsonV2.SerializeCanonical(v11ObservationRequest);
var v11Trust = new CSharpHlsGeneratorAttestationTrustV1("synthetic-v11", v11PublicKey, Sha(v11PublicKey))
{
    PinnedSandboxRequests = new Dictionary<string, ReadOnlyMemory<byte>> { [Sha(v11RequestDocument)] = v11RequestDocument }
};
var v11Attestation = RoslynGeneratorExecutionAttestationV1Codec.Sign("synthetic-v11",
    v11SyntheticKey.ExportPkcs8PrivateKeyPem(), Sha(v11RequestDocument), v11PreGeneratorSha256,
    CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(v11GeneratedManifest), v11GeneratedManifest.Sources.Count,
    v11ObservationRequest, SandboxReceipt(v11ObservationRequest), DateTimeOffset.UtcNow);
CSharpHlsSnapshotV1 v11ObservedSnapshot = v11GeneratedManifest.AttachToSnapshot(
    v11GeneratorCapture.Snapshot, v11GeneratorCapture.Configuration, hlsToolchain, v11ObservationRequest, v11Attestation);
byte[] v11ObservedBytes = JsonSerializer.SerializeToUtf8Bytes(
    v11GeneratorCapture with { Snapshot = v11ObservedSnapshot }, captureJson);
CSharpHlsSemanticContextBindingResultV1 observedV11 = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    v11ObservedBytes, Sha(v11ObservedBytes), semanticFactoryContextBytes, v11Trust);
Check(observedV11.Status == "Ready" && observedV11.ContextBytes is not null,
    $"capture v11 must carry root analyzer lineage and graph properties through request v17: {observedV11.Code} {observedV11.Message}");
CSharpHlsGeneratorInputCaptureV1 nuGetEffectGeneratorInputs = new([], [], [], [], [], noAddedNuGetEffectProfile);
CSharpHlsProjectCaptureResultV1 nuGetEffectCapture = semanticFactoryCapture with
{
    SchemaVersion = CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects,
    GraphRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(semanticFactorySnapshot.SourceRoot)),
    BuildImports = [],
    UseSdkRoslynForCompanion = false,
    Snapshot = semanticFactorySnapshot with
    {
        GeneratorInputs = nuGetEffectGeneratorInputs,
        NullableMode = "disable", ImplicitUsingsMode = "disable",
        LanguageVersion = "15.0", OutputType = "Library"
    }
};
byte[] nuGetEffectCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(nuGetEffectCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
byte[] nuGetEffectContextBytes = JsonSerializer.SerializeToUtf8Bytes(semanticFactoryContext,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticContextBindingResultV1 nuGetEffectBinding = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
    nuGetEffectCaptureBytes, Sha(nuGetEffectCaptureBytes), nuGetEffectContextBytes);
Check(nuGetEffectBinding.Status == "Ready" && nuGetEffectBinding.ContextBytes is not null,
    $"capture v8 companion binding must account for NuGet build-effect digest: {nuGetEffectBinding.Code} {nuGetEffectBinding.Message}");
CSharpHlsSemanticRequestContextV1 nuGetEffectContext = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(
    nuGetEffectBinding.ContextBytes!, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
CSharpHlsSemanticRequestFactoryResultV1 nuGetEffectRequest = CSharpHlsSemanticRequestFactoryV1.Create(
    nuGetEffectCaptureBytes, Sha(nuGetEffectCaptureBytes), nuGetEffectContext);
Check(nuGetEffectRequest.Status == "Ready" && nuGetEffectRequest.RequestBytes is not null &&
      CSharpHlsRequestReaderV2.Read(nuGetEffectRequest.RequestBytes, nuGetEffectRequest.RequestSha256!).Request?.SchemaVersion ==
          CSharpHlsRequestReaderV2.SchemaWithNuGetBuildEffects &&
      JsonSerializer.Serialize(CSharpHlsRequestReaderV2.Read(nuGetEffectRequest.RequestBytes, nuGetEffectRequest.RequestSha256!).Request?.Snapshot.GeneratorInputs?.NuGetBuildEffects) ==
          JsonSerializer.Serialize(noAddedNuGetEffectProfile),
    $"capture v8 must map the pinned NuGet build-effect profile into canonical request v14: {nuGetEffectRequest.Code} {nuGetEffectRequest.Message}");
JsonNode legacyV13WithNuGetEffects = JsonNode.Parse(nuGetEffectRequest.RequestBytes!)!;
legacyV13WithNuGetEffects["schemaVersion"] = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType;
Check(CSharpHlsRequestReaderV2.Read(JsonSerializer.SerializeToUtf8Bytes(legacyV13WithNuGetEffects),
        Sha(JsonSerializer.SerializeToUtf8Bytes(legacyV13WithNuGetEffects))).Status == "Refused",
    "request v13 must refuse a smuggled NuGet build-effect profile");
JsonNode legacyV13WithNullNuGetEffects = JsonNode.Parse(nuGetEffectRequest.RequestBytes!)!;
legacyV13WithNullNuGetEffects["schemaVersion"] = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType;
legacyV13WithNullNuGetEffects["snapshot"]!["generatorInputs"]!["nuGetBuildEffects"] = null;
byte[] legacyV13WithNullNuGetEffectsBytes = JsonSerializer.SerializeToUtf8Bytes(legacyV13WithNullNuGetEffects);
Check(CSharpHlsRequestReaderV2.Read(legacyV13WithNullNuGetEffectsBytes, Sha(legacyV13WithNullNuGetEffectsBytes)).Status == "Refused",
    "request v13 must refuse an explicitly null smuggled NuGet build-effect profile");
CSharpHlsProjectCaptureResultV1 graphRootSemanticCapture = semanticFactoryCapture with
{
    SchemaVersion = CSharpHlsProjectCaptureV1.SchemaWithGraphRoot,
    GraphRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(semanticFactorySnapshot.SourceRoot)),
    BuildImports = [],
    Snapshot = semanticFactorySnapshot with { NullableMode = "disable", ImplicitUsingsMode = "disable" }
};
byte[] graphRootSemanticCaptureBytes = JsonSerializer.SerializeToUtf8Bytes(graphRootSemanticCapture,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticRequestFactoryResultV1 graphRootSemanticRequest = CSharpHlsSemanticRequestFactoryV1.Create(
    graphRootSemanticCaptureBytes, Sha(graphRootSemanticCaptureBytes), semanticFactoryContext);
Check(graphRootSemanticRequest.Status == "Ready" && graphRootSemanticRequest.RequestBytes is not null &&
      CSharpHlsRequestReaderV2.Read(graphRootSemanticRequest.RequestBytes, graphRootSemanticRequest.RequestSha256!).Request?.SchemaVersion ==
          CSharpHlsRequestReaderV2.SchemaWithCompilerProfile,
    $"capture v4 must pass graphRoot validation and create a canonical request v11: {graphRootSemanticRequest.Code} {graphRootSemanticRequest.Message}");
CSharpHlsProjectCaptureResultV1 graphRootOutsideNode = graphRootSemanticCapture with
{
    Snapshot = graphRootSemanticCapture.Snapshot with
    {
        ProjectReferences = [graphChild with
        {
            SourceRoot = Path.GetFullPath(Path.Combine(graphRootSemanticCapture.GraphRoot!, "..", "outside")),
            NullableMode = "disable", ImplicitUsingsMode = "disable"
        }]
    }
};
byte[] graphRootOutsideNodeBytes = JsonSerializer.SerializeToUtf8Bytes(graphRootOutsideNode,
    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
CSharpHlsSemanticRequestFactoryResultV1 graphRootOutsideNodeResult = CSharpHlsSemanticRequestFactoryV1.Create(
    graphRootOutsideNodeBytes, Sha(graphRootOutsideNodeBytes), semanticFactoryContext);
Check(graphRootOutsideNodeResult.Status == "Refused" && graphRootOutsideNodeResult.Code == "CWHLS1002",
    "request factory must refuse capture v4 ProjectReference source roots outside graphRoot");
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
string duplicateSemanticContextPath = Path.Combine(projectRoot, "semantic-factory-context-duplicate.json");
string duplicateSemanticOutputPath = Path.Combine(projectRoot, "semantic-factory-request-duplicate.json");
string ordinaryContextJson = Encoding.UTF8.GetString(await File.ReadAllBytesAsync(semanticFactoryContextPath));
string duplicateContextJson = ordinaryContextJson.TrimEnd().TrimEnd('}') +
    ",\"schemaVersion\":\"" + CSharpHlsSemanticRequestFactoryV1.ContextSchema + "\"}";
await File.WriteAllTextAsync(duplicateSemanticContextPath, duplicateContextJson, Encoding.UTF8);
TextWriter duplicateSemanticErrorOriginal = Console.Error;
using var duplicateSemanticError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int duplicateSemanticContextExit;
try
{
    Console.SetError(duplicateSemanticError);
    duplicateSemanticContextExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
        "--capture", semanticFactoryCapturePath, "--capture-sha256", Sha(semanticFactoryCaptureBytes),
        "--context", duplicateSemanticContextPath, "--output", duplicateSemanticOutputPath]);
}
finally { Console.SetError(duplicateSemanticErrorOriginal); }
Check(duplicateSemanticContextExit == 2 && !File.Exists(duplicateSemanticOutputPath) &&
      duplicateSemanticError.ToString().Contains("CWHLS1002", StringComparison.Ordinal),
    "request-from-capture CLI must refuse duplicate typed-context properties before writing a request");
string duplicateSemanticCapturePath = Path.Combine(projectRoot, "semantic-factory-capture-duplicate.json");
string duplicateSemanticCaptureOutputPath = Path.Combine(projectRoot, "semantic-factory-request-capture-duplicate.json");
string ordinaryCaptureJson = Encoding.UTF8.GetString(semanticFactoryCaptureBytes);
string duplicateCaptureJson = ordinaryCaptureJson.Replace("{\"schemaVersion\":",
    "{\"schemaVersion\":\"duplicate\",\"schemaVersion\":", StringComparison.Ordinal);
Check(duplicateCaptureJson != ordinaryCaptureJson,
    "request-from-capture duplicate-property fixture must modify the raw capture");
byte[] duplicateSemanticCaptureBytes = Encoding.UTF8.GetBytes(duplicateCaptureJson);
await File.WriteAllBytesAsync(duplicateSemanticCapturePath, duplicateSemanticCaptureBytes);
TextWriter duplicateSemanticCaptureErrorOriginal = Console.Error;
using var duplicateSemanticCaptureError = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
int duplicateSemanticCaptureExit;
try
{
    Console.SetError(duplicateSemanticCaptureError);
    duplicateSemanticCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "request-from-capture",
        "--capture", duplicateSemanticCapturePath, "--capture-sha256", Sha(duplicateSemanticCaptureBytes),
        "--context", semanticFactoryContextPath, "--output", duplicateSemanticCaptureOutputPath]);
}
finally { Console.SetError(duplicateSemanticCaptureErrorOriginal); }
Check(duplicateSemanticCaptureExit == 2 && !File.Exists(duplicateSemanticCaptureOutputPath) &&
      duplicateSemanticCaptureError.ToString().Contains("CWHLS1002", StringComparison.Ordinal),
    "request-from-capture CLI must refuse duplicate raw-capture properties despite a matching external SHA and write no request");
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
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
        ProjectReferences = [graphWithNodeInputsChild with
        {
            GeneratorInputs = changedChildInputs,
            NullableMode = null,
            ImplicitUsingsMode = null,
            LanguageVersion = null,
            OutputType = null
        }]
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
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null,
        ProjectReferences = graphWithNodeInputsSnapshot.ProjectReferences!.Select(node => node with
        {
            GeneratedSources = null,
            NullableMode = null,
            ImplicitUsingsMode = null,
            LanguageVersion = null,
            OutputType = null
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
byte[] graphGeneratorInventory = JsonSerializer.SerializeToUtf8Bytes(new
{
    schema = "circuitweave.csharp-hls-generator-request-pins/v1",
    requests = new[] { combinedRootRequestBytes, leafRequestDocument }.Select(bytes => new
    {
        sha256 = Sha(bytes), base64 = Convert.ToBase64String(bytes)
    })
});
string graphGeneratorInventoryPath = Path.Combine(projectRoot, "project-graph-generator-pins.json");
await File.WriteAllBytesAsync(graphGeneratorInventoryPath, graphGeneratorInventory);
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
            "--generator-attestation-key-id", graphAttestationKeyId,
            "--generator-request-pins", graphGeneratorInventoryPath, "--generator-request-pins-sha256", Sha(graphGeneratorInventory)]);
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
            "--generator-attestation-key-id", graphAttestationKeyId,
            "--generator-request-pins", graphGeneratorInventoryPath, "--generator-request-pins-sha256", Sha(graphGeneratorInventory)]);
    }
    finally { Console.SetOut(graphOutputOriginal); }
    Check(graphProducerExit == 0 && graphOutput.ToString().Contains(attachedGraphDigest, StringComparison.Ordinal),
        "CLI producer must verify signed v9 root and ProjectReference attestations and publish their generated outputs: " + graphOutput);
    JsonElement graphReceipt = JsonDocument.Parse(graphOutput.ToString()).RootElement;
    string graphManifestPath = graphReceipt.GetProperty("publication").GetString()!;
    using JsonDocument graphManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(graphManifestPath));
    JsonElement graphArtifacts = graphManifest.RootElement.GetProperty("artifacts");
    JsonElement graphProducerReceipt = graphReceipt.GetProperty("receipt");
    string graphGeneratedDisplayPath = "project/" + generatorLeafNode.ProjectId + "/" + leafManifest.Sources.Single().Path;
    string rootGeneratedDisplayPath = combinedRootManifest.Sources.Single().Path;
    JsonElement sourceInventoryArtifact = graphArtifacts.EnumerateArray().Single(artifact =>
        artifact.GetProperty("id").GetString() == "csharp-hls-source-inventory");
    string sourceInventoryPath = Path.Combine(Path.GetDirectoryName(graphManifestPath)!,
        sourceInventoryArtifact.GetProperty("relativePath").GetString()!);
    using JsonDocument sourceInventoryDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(sourceInventoryPath));
    Check(!graphProducerReceipt.TryGetProperty("generatedSources", out _) &&
          sourceInventoryDocument.RootElement.GetProperty("generatedSourceFiles").EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == graphGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == leafManifest.Sources.Single().Sha256) &&
          sourceInventoryDocument.RootElement.GetProperty("generatedSourceFiles").EnumerateArray().Any(source =>
              source.GetProperty("path").GetString() == rootGeneratedDisplayPath &&
              source.GetProperty("sha256").GetString() == combinedRootManifest.Sources.Single().Sha256),
        "bounded receipt must omit duplicate generated-source rows while the pinned source inventory retains root and ProjectReference outputs");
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
        Check(childRootEntry.RtlStatus == "NotRun" && childRootEntry.RtlCode == "CWHLS2105" &&
              childRootEntry.RtlArtifactId is null && childRootEntry.RtlMapping == "Unmapped" &&
              graphArtifacts.EnumerateArray().Any(artifact => artifact.GetProperty("id").GetString() == childRootEntry.DesignArtifactId &&
                  artifact.GetProperty("sha256").GetString() == childRootEntry.DesignArtifactSha256),
            $"a firtool pin must not launch or claim RTL without the qualified isolated ToolBridge, while validated HWIR remains published: status={childRootEntry.RtlStatus}, code={childRootEntry.RtlCode}, hwir={childRootEntry.DesignArtifactId}, path={firtoolPath}");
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
    Snapshot = sdkDefaultCapture.Snapshot with
    {
        GeneratorInputs = null,
        NullableMode = null,
        ImplicitUsingsMode = null,
        LanguageVersion = null,
        OutputType = null
    },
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
    retainedPublicationStdout = positiveOutput.ToString();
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
    bool firtoolPinSupplied = !string.IsNullOrWhiteSpace(firtoolPath);
    string expectedRtlMapping = "Unmapped";
    using JsonDocument producerOutput = JsonDocument.Parse(positiveOutput.ToString());
    JsonElement receiptView = producerOutput.RootElement.GetProperty("receipt");
    JsonElement publicationEvidencePointer = producerOutput.RootElement.GetProperty("publicationEvidence");
    JsonElement atomicReceiptPointer = producerOutput.RootElement.GetProperty("atomicReceipt");
    Check(publicationEvidencePointer.GetProperty("schema").GetString() ==
              "circuitweave.csharp-hls-publication-evidence/v3" &&
          publicationEvidencePointer.GetProperty("artifactId").GetString() == "csharp-hls-publication-evidence" &&
          publicationEvidencePointer.GetProperty("sha256").GetString()?.Length == 64,
        "producer response must identify the manifest-included bounded evidence artifact");
    Check(atomicReceiptPointer.GetProperty("schema").GetString() ==
              "circuitweave.csharp-hls-atomic-receipt/v5" &&
          atomicReceiptPointer.GetProperty("artifactId").GetString() == "csharp-hls-atomic-receipt" &&
          atomicReceiptPointer.GetProperty("sha256").GetString()?.Length == 64,
        "producer response must identify the bounded receipt committed inside the atomic artifact set");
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
          !receiptView.TryGetProperty("generatedSources", out _) &&
          receiptView.GetProperty("sourceIdentity").GetProperty("repository").GetString() == positiveRequest.SourceIdentity.Repository &&
          receiptView.GetProperty("sourceIdentity").GetProperty("commit").GetString() == positiveRequest.SourceIdentity.Commit &&
          receiptView.GetProperty("root").GetProperty("selector").GetString()!.Length <= 8192 &&
          receiptView.GetProperty("rootResolution").EnumerateArray().All(r => r.GetProperty("message").GetString()!.Length <= 512) &&
          receiptView.GetProperty("root").GetProperty("sourceSha256").GetString() == Sha(positiveSource) &&
          receiptView.GetProperty("hwir").GetProperty("previewSha256").GetString()?.Length == 64 &&
          receiptView.GetProperty("sourceMap").GetProperty("previewSha256").GetString()?.Length == 64 &&
          receiptView.GetProperty("rtl").GetProperty("mapping").GetString() == expectedRtlMapping &&
          receiptView.GetProperty("rtl").GetProperty("status").GetString() == "NotRun" &&
          (!firtoolPinSupplied || receiptView.GetProperty("rtl").GetProperty("code").GetString() == "CWHLS2105") &&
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
    if (receiptView.GetProperty("rtl").GetProperty("status").GetString() != "CandidateOnly")
        Check(receiptView.GetProperty("rtl").GetProperty("scalarAdmissionSha256").ValueKind == JsonValueKind.Null &&
              receiptView.GetProperty("rtl").GetProperty("loweringDigest").ValueKind == JsonValueKind.Null,
            "bounded receipt must leave backend workspace digests null when RTL emission did not run");
    byte[] stableManifestBeforeOversizeCheck = await File.ReadAllBytesAsync(acceptedPointerPath);
    bool overBoundReceiptRefused = false;
    try { _ = CSharpHlsProducerReceiptContractV1.SerializeBounded(new { payload = new string('x', 512 * 1024) }); }
    catch (InvalidDataException) { overBoundReceiptRefused = true; }
    byte[] stableManifestAfterOversizeCheck = await File.ReadAllBytesAsync(acceptedPointerPath);
    Check(overBoundReceiptRefused && stableManifestBeforeOversizeCheck.SequenceEqual(stableManifestAfterOversizeCheck),
        "receipt size preflight must refuse a response beyond Studio's 512 KiB cap without mutating the stable manifest");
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
    JsonElement evidenceArtifact = artifacts.EnumerateArray().Single(a =>
        a.GetProperty("id").GetString() == "csharp-hls-publication-evidence");
    byte[] evidenceBytes = await File.ReadAllBytesAsync(ArtifactPath("csharp-hls-publication-evidence"));
    using JsonDocument publicationEvidence = JsonDocument.Parse(evidenceBytes);
    JsonElement evidence = publicationEvidence.RootElement;
    bool EvidencePinMatches(string property)
    {
        JsonElement pin = evidence.GetProperty(property);
        JsonElement manifestArtifact = artifacts.EnumerateArray().Single(a =>
            a.GetProperty("id").GetString() == pin.GetProperty("artifactId").GetString());
        return pin.GetProperty("sha256").GetString() == manifestArtifact.GetProperty("sha256").GetString();
    }
    JsonElement evidenceRtl = evidence.GetProperty("rtl");
    bool rtlEvidenceMatches = evidenceRtl.ValueKind == JsonValueKind.Null ||
        artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() ==
            evidenceRtl.GetProperty("artifactId").GetString() &&
            a.GetProperty("sha256").GetString() == evidenceRtl.GetProperty("sha256").GetString());
    Check(evidence.GetProperty("schema").GetString() == "circuitweave.csharp-hls-publication-evidence/v3" &&
          evidence.GetProperty("status").GetString() == "CandidateOnly" &&
          evidence.GetProperty("verificationStatus").GetString() == "NotRun" &&
          evidence.GetProperty("requestSha256").GetString() == Sha(positiveBytes) &&
          evidence.GetProperty("producerImageSha256").GetString() == producerImageShaForTests &&
          evidence.GetProperty("producerSourceSnapshotSha256").GetString() == producerSourceSnapshotShaForTests &&
          evidence.GetProperty("rootId").GetString() == "hls-smoke-add" &&
          evidence.GetProperty("rtlMapping").GetString() == expectedRtlMapping &&
          evidence.GetProperty("canonicalHwirSha256").GetString()?.Length == 64 &&
          Sha(evidenceBytes) == evidenceArtifact.GetProperty("sha256").GetString() &&
          !evidence.TryGetProperty("manifestSha256", out _) &&
          !evidence.TryGetProperty("studioSnapshotSha256", out _) &&
          EvidencePinMatches("sourceInventory") && EvidencePinMatches("capturedSources") &&
          EvidencePinMatches("sourceClassification") && EvidencePinMatches("hwir") &&
          EvidencePinMatches("designIndex") && EvidencePinMatches("rtlLocationMap") && rtlEvidenceMatches,
        "atomic producer evidence artifact must bind request/producer identity and exact source, HWIR, index, RTL, and location-map pins without a manifest self-reference");
    CSharpHlsPublicationEvidenceV1 evidenceModel = JsonSerializer.Deserialize<CSharpHlsPublicationEvidenceV1>(
        evidenceBytes, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
    bool exactWithoutCandidateRtlRefused = false;
    try
    {
        _ = CSharpHlsPublicationEvidenceCodecV2.Serialize(evidenceModel with
        {
            RtlStatus = "NotRun", RtlMapping = "ExactLocationCandidate", Rtl = null
        });
    }
    catch (InvalidDataException) { exactWithoutCandidateRtlRefused = true; }
    Check(exactWithoutCandidateRtlRefused,
        "publication evidence must refuse ExactLocationCandidate when RTL is NotRun and has no artifact pin");
    bool exactWithoutVerifierEvidenceRefused = false;
    try
    {
        _ = CSharpHlsPublicationEvidenceCodecV2.Serialize(evidenceModel with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate",
            Rtl = evidenceModel.Rtl ?? new("rtl-000", new string('b', 64))
        });
    }
    catch (InvalidDataException) { exactWithoutVerifierEvidenceRefused = true; }
    Check(exactWithoutVerifierEvidenceRefused,
        "publication evidence v2 must retain its Unmapped-only contract");
    CSharpHlsPublicationEvidenceV3 evidenceV3Model = JsonSerializer.Deserialize<CSharpHlsPublicationEvidenceV3>(
        evidenceBytes, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
    bool exactV3EvidenceRefused = false;
    try
    {
        _ = CSharpHlsPublicationEvidenceCodecV3.Serialize(evidenceV3Model with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate",
            Rtl = evidenceV3Model.Rtl ?? new("rtl-000", new string('b', 64))
        });
    }
    catch (InvalidDataException) { exactV3EvidenceRefused = true; }
    Check(exactV3EvidenceRefused,
        "publication evidence v3 must refuse ExactLocationCandidate without independent source-to-RTL equivalence evidence");
    bool canonicalHwirPinMismatchRefused = false;
    try
    {
        _ = CSharpHlsPublicationEvidenceCodecV3.Serialize(evidenceV3Model with
        {
            CanonicalHwirSha256 = new string('0', 64)
        });
    }
    catch (InvalidDataException) { canonicalHwirPinMismatchRefused = true; }
    Check(canonicalHwirPinMismatchRefused,
        "publication evidence v3 must refuse a canonical HWIR digest that differs from its pinned artifact SHA");
    bool exactV4ReceiptRefused = false;
    try
    {
        _ = CSharpHlsAtomicProducerReceiptCodecV4.Serialize(evidenceV3Model with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate",
            Rtl = evidenceV3Model.Rtl ?? new("rtl-000", new string('b', 64))
        });
    }
    catch (InvalidDataException) { exactV4ReceiptRefused = true; }
    Check(exactV4ReceiptRefused,
        "atomic receipt v4 must refuse ExactLocationCandidate without independent source-to-RTL equivalence evidence");
    bool exactV5ReceiptRefused = false;
    try
    {
        _ = CSharpHlsAtomicProducerReceiptCodecV5.Serialize(evidenceV3Model with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate",
            Rtl = evidenceV3Model.Rtl ?? new("rtl-000", new string('b', 64))
        }, new(CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId, new string('a', 64)));
    }
    catch (InvalidDataException) { exactV5ReceiptRefused = true; }
    Check(exactV5ReceiptRefused,
        "atomic receipt v5 must preserve Unmapped even with backend-emission evidence");
    bool v5EmissionPinRequiredForCandidate = false;
    try
    {
        _ = CSharpHlsAtomicProducerReceiptCodecV5.Serialize(evidenceV3Model with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "Unmapped",
            Rtl = evidenceV3Model.Rtl ?? new("rtl-000", new string('b', 64))
        }, null);
    }
    catch (InvalidDataException) { v5EmissionPinRequiredForCandidate = true; }
    Check(v5EmissionPinRequiredForCandidate,
        "atomic receipt v5 must require a backend-emission evidence pin when candidate RTL is present");
    CSharpHlsBackendEmissionEvidenceV1 emissionFixture = new(
        CSharpHlsBackendEmissionEvidenceCodecV1.Schema, "CandidateOnly", evidenceV3Model.RootId,
        CSharpHlsBackendEmissionEvidenceCodecV1.ContractVersion, receiptView.GetProperty("root").GetProperty("module").GetString()!,
        evidenceV3Model.Hwir, new string('1', 64), new string('2', 64), "1.160.0", new string('3', 64),
        receiptView.GetProperty("root").GetProperty("module").GetString() + ".f", new string('4', 64),
        new string('5', 64), new string('6', 64), new string('7', 64),
        evidenceV3Model.Rtl ?? new("rtl-000", new string('8', 64)));
    byte[] emissionFixtureBytes = CSharpHlsBackendEmissionEvidenceCodecV1.Serialize(emissionFixture);
    using (JsonDocument emissionFixtureDocument = JsonDocument.Parse(emissionFixtureBytes))
        Check(emissionFixtureDocument.RootElement.GetProperty("schema").GetString() == CSharpHlsBackendEmissionEvidenceCodecV1.Schema &&
              emissionFixtureBytes.Length <= CSharpHlsBackendEmissionEvidenceCodecV1.MaximumBytes,
            "backend-emission evidence codec must serialize bounded positive candidate handoff evidence");
    bool unsafeEmissionFileListRefused = false;
    try
    {
        _ = CSharpHlsBackendEmissionEvidenceCodecV1.Serialize(emissionFixture with { FileListPath = "../escape.f" });
    }
    catch (InvalidDataException) { unsafeEmissionFileListRefused = true; }
    Check(unsafeEmissionFileListRefused,
        "backend-emission evidence must refuse a path that escapes the fixed relative filelist contract");
    bool exactCandidateWithoutRtlPinRefused = false;
    try
    {
        _ = CSharpHlsAtomicProducerReceiptCodecV3.Serialize(evidenceModel with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate", Rtl = null
        }, new(CSharpHlsRtlLocationMapCodecV1.ArtifactId, new string('a', 64)));
    }
    catch (InvalidDataException) { exactCandidateWithoutRtlPinRefused = true; }
    Check(exactCandidateWithoutRtlPinRefused,
        "atomic receipt v3 must refuse ExactLocationCandidate without a pinned RTL artifact");
    bool exactCandidateWithRtlPinRefused = false;
    try
    {
        _ = CSharpHlsAtomicProducerReceiptCodecV3.Serialize(evidenceModel with
        {
            RtlStatus = "CandidateOnly", RtlMapping = "ExactLocationCandidate",
            Rtl = evidenceModel.Rtl ?? new("rtl-000", new string('b', 64))
        }, new(CSharpHlsRtlLocationMapCodecV1.ArtifactId, new string('a', 64)));
    }
    catch (InvalidDataException) { exactCandidateWithRtlPinRefused = true; }
    Check(exactCandidateWithRtlPinRefused,
        "atomic receipt v3 must retain its Unmapped-only contract");
    JsonElement atomicReceiptArtifact = artifacts.EnumerateArray().Single(a =>
        a.GetProperty("id").GetString() == "csharp-hls-atomic-receipt");
    byte[] atomicReceiptBytes = await File.ReadAllBytesAsync(ArtifactPath("csharp-hls-atomic-receipt"));
    using JsonDocument atomicReceiptDocument = JsonDocument.Parse(atomicReceiptBytes);
    JsonElement atomicReceipt = atomicReceiptDocument.RootElement;
    Check(Sha(atomicReceiptBytes) == atomicReceiptArtifact.GetProperty("sha256").GetString() &&
          Sha(atomicReceiptBytes) == atomicReceiptPointer.GetProperty("sha256").GetString() &&
          atomicReceipt.GetProperty("schema").GetString() == atomicReceiptPointer.GetProperty("schema").GetString() &&
          atomicReceipt.GetProperty("requestSha256").GetString() == receiptView.GetProperty("requestSha256").GetString() &&
          atomicReceipt.GetProperty("producerImageSha256").GetString() == receiptView.GetProperty("producerImageSha256").GetString() &&
          atomicReceipt.GetProperty("producerSourceSnapshotSha256").GetString() == receiptView.GetProperty("producerSourceSnapshotSha256").GetString() &&
          atomicReceipt.GetProperty("canonicalHwirSha256").GetString() == receiptView.GetProperty("hwir").GetProperty("canonicalSha256").GetString() &&
          atomicReceipt.GetProperty("hwir").GetProperty("sha256").GetString() == atomicReceipt.GetProperty("canonicalHwirSha256").GetString() &&
          receiptView.GetProperty("hwir").GetProperty("previewSha256").GetString() != atomicReceipt.GetProperty("canonicalHwirSha256").GetString() &&
          atomicReceipt.GetProperty("sourceInventory").GetProperty("sha256").GetString() ==
              artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-source-inventory").GetProperty("sha256").GetString() &&
          atomicReceipt.GetProperty("capturedSources").GetProperty("sha256").GetString() ==
              artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-captured-sources").GetProperty("sha256").GetString() &&
          atomicReceipt.GetProperty("rtlMapping").GetString() == expectedRtlMapping &&
          atomicReceipt.GetProperty("schema").GetString() == "circuitweave.csharp-hls-atomic-receipt/v5" &&
          atomicReceipt.GetProperty("rtlLocationMap").GetProperty("artifactId").GetString() ==
              CSharpHlsRtlLocationMapCodecV1.ArtifactId &&
          atomicReceipt.GetProperty("verificationStatus").GetString() == "NotRun" &&
          !atomicReceipt.TryGetProperty("manifestSha256", out _) &&
          !atomicReceipt.TryGetProperty("studioSnapshotSha256", out _),
        "atomic bounded receipt must bind the same request/producer and published artifact pins as the post-publication envelope without self-referential digests");
    JsonElement emissionPin = atomicReceipt.GetProperty("backendEmission");
    bool emissionEvidenceMatches = false;
    if (atomicReceipt.GetProperty("rtlStatus").GetString() == "CandidateOnly")
    {
        Check(emissionPin.ValueKind == JsonValueKind.Object &&
              emissionPin.GetProperty("artifactId").GetString() == CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId,
            "atomic receipt v5 must pin backend-emission evidence for a candidate RTL output");
        JsonElement emissionArtifact = artifacts.EnumerateArray().Single(a =>
            a.GetProperty("id").GetString() == CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId);
        byte[] emissionBytes = await File.ReadAllBytesAsync(ArtifactPath(CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId));
        using JsonDocument emissionDocument = JsonDocument.Parse(emissionBytes);
        JsonElement emission = emissionDocument.RootElement;
        emissionEvidenceMatches = Sha(emissionBytes) == emissionArtifact.GetProperty("sha256").GetString() &&
            Sha(emissionBytes) == emissionPin.GetProperty("sha256").GetString() &&
            emissionBytes.Length == emissionArtifact.GetProperty("byteLength").GetInt32() &&
            emissionBytes.Length <= CSharpHlsBackendEmissionEvidenceCodecV1.MaximumBytes &&
            emission.GetProperty("schema").GetString() == CSharpHlsBackendEmissionEvidenceCodecV1.Schema &&
            emission.GetProperty("status").GetString() == "CandidateOnly" &&
            emission.GetProperty("rootId").GetString() == atomicReceipt.GetProperty("rootId").GetString() &&
            emission.GetProperty("hwir").GetProperty("artifactId").GetString() == atomicReceipt.GetProperty("hwir").GetProperty("artifactId").GetString() &&
            emission.GetProperty("hwir").GetProperty("sha256").GetString() == atomicReceipt.GetProperty("canonicalHwirSha256").GetString() &&
            emission.GetProperty("rtl").GetProperty("artifactId").GetString() == atomicReceipt.GetProperty("rtl").GetProperty("artifactId").GetString() &&
            emission.GetProperty("rtl").GetProperty("sha256").GetString() == atomicReceipt.GetProperty("rtl").GetProperty("sha256").GetString() &&
            emission.GetProperty("scalarAdmissionSha256").GetString() == receiptView.GetProperty("rtl").GetProperty("scalarAdmissionSha256").GetString() &&
            emission.GetProperty("loweringDigest").GetString() == receiptView.GetProperty("rtl").GetProperty("loweringDigest").GetString() &&
            emission.GetProperty("firtoolSha256").GetString() == receiptView.GetProperty("rtl").GetProperty("firtoolSha256").GetString() &&
            emission.GetProperty("mlirSha256").GetString()?.Length == 64 &&
            emission.GetProperty("versionAuditSha256").GetString()?.Length == 64 &&
            emission.GetProperty("exportAuditSha256").GetString()?.Length == 64 &&
            atomicReceipt.GetProperty("rtlMapping").GetString() == "Unmapped" &&
            atomicReceipt.GetProperty("verificationStatus").GetString() == "NotRun";
    }
    else
        emissionEvidenceMatches = emissionPin.ValueKind == JsonValueKind.Null &&
            !artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId);
    Check(emissionEvidenceMatches,
        "backend-emission evidence must bind canonical HWIR, selected RTL and pinned firtool/audit digests without promoting mapping or verification");
    JsonElement indexArtifact = artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == "csharp-hls-design-index");
    byte[] designIndexBytes = await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        indexArtifact.GetProperty("relativePath").GetString()!));
    CSharpHlsDesignIndexV1 designIndex = CSharpHlsDesignIndexCodecV1.Parse(designIndexBytes);
    CSharpHlsDesignIndexEntryV1? emittedRootIndex = designIndex.Roots.SingleOrDefault(root =>
        root.RootId == atomicReceipt.GetProperty("rootId").GetString());
    if (atomicReceipt.GetProperty("rtlStatus").GetString() == "CandidateOnly")
    {
        using JsonDocument emittedEvidenceDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(
            ArtifactPath(CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId)));
        JsonElement emittedHwirPin = emittedEvidenceDocument.RootElement.GetProperty("hwir");
        Check(emittedRootIndex is not null &&
              emittedRootIndex.CanonicalHwirSha256 == emittedRootIndex.DesignArtifactSha256 &&
              emittedRootIndex.CanonicalHwirSha256 != emittedRootIndex.ValidatorDigest &&
              emittedHwirPin.GetProperty("sha256").GetString() == emittedRootIndex.DesignArtifactSha256 &&
              atomicReceipt.GetProperty("canonicalHwirSha256").GetString() == emittedRootIndex.DesignArtifactSha256,
            "backend emission must bind the raw canonical HWIR artifact SHA while keeping the validator digest in its separate domain");
    }
    JsonElement rtlLocationMapArtifact = artifacts.EnumerateArray().Single(a =>
        a.GetProperty("id").GetString() == CSharpHlsRtlLocationMapCodecV1.ArtifactId);
    byte[] rtlLocationMapBytes = await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        rtlLocationMapArtifact.GetProperty("relativePath").GetString()!));
    CSharpHlsRtlLocationMapV1 rtlLocationMap = CSharpHlsRtlLocationMapCodecV1.Read(rtlLocationMapBytes);
    Check(Sha(rtlLocationMapBytes) == rtlLocationMapArtifact.GetProperty("sha256").GetString() &&
          atomicReceipt.GetProperty("rtlLocationMap").GetProperty("sha256").GetString() ==
              rtlLocationMapArtifact.GetProperty("sha256").GetString() &&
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
    CSharpHlsRtlLocationRowV1 addLocation = rtlLocationMap.Roots.Single(row => row.RootId == "hls-smoke-add");
    bool allPublishedLocationsUnmapped = rtlLocationMap.Roots.All(row => row.Status == "Unmapped" &&
        row.Reason is { Length: > 0 and <= 512 } &&
        row.SymbolIdentitySha256 is null && row.SourcePath is null && row.SourceSha256 is null &&
        row.SourceSpanStart is null && row.SourceSpanLength is null && row.SourceSpanSha256 is null &&
        row.SourceLine is null && row.SourceColumn is null && row.HwirArtifactId is null &&
        row.CanonicalHwirSha256 is null && row.HwirOutputNodeId is null && row.RtlArtifactId is null &&
        row.RtlArtifactSha256 is null && row.RtlModule is null && row.RtlSignal is null &&
        row.RtlLine is null && row.RtlColumn is null);
    bool noRtlClaimedWithoutIsolation = designIndex.Roots.Where(root => root.Status == "CandidateHwirPublished")
        .All(root => root.RtlStatus == "NotRun" && root.RtlCode == "CWHLS2105" && root.RtlArtifactId is null &&
            root.RtlArtifactSha256 is null);
    Check(allPublishedLocationsUnmapped && noRtlClaimedWithoutIsolation &&
          evidence.GetProperty("rtlMapping").GetString() == addLocation.Status &&
          atomicReceipt.GetProperty("rtlMapping").GetString() == addLocation.Status &&
          designIndex.Roots.All(root => root.RtlMapping ==
              rtlLocationMap.Roots.Single(row => row.RootId == root.RootId).Status),
        "producer must leave RTL lineage Unmapped and avoid claiming RTL without a qualified isolated native ToolBridge");
    if (atomicReceipt.GetProperty("rtlStatus").GetString() == "CandidateOnly")
    {
        string attachRoot = atomicReceipt.GetProperty("rootId").GetString()!;
        using JsonDocument attachIndexDocument = JsonDocument.Parse(designIndexBytes);
        JsonElement attachRootJson = attachIndexDocument.RootElement.GetProperty("roots").EnumerateArray()
            .Single(r => r.GetProperty("rootId").GetString() == attachRoot);
        JsonElement attachRtlPin = atomicReceipt.GetProperty("rtl");
        byte[] attachRtlBytes = await File.ReadAllBytesAsync(ArtifactPath(attachRtlPin.GetProperty("artifactId").GetString()!));
        JsonElement attachInventory = JsonDocument.Parse(await File.ReadAllBytesAsync(ArtifactPath("csharp-hls-source-inventory"))).RootElement;
        JsonElement attachCaptured = JsonDocument.Parse(await File.ReadAllBytesAsync(ArtifactPath("csharp-hls-captured-sources"))).RootElement;
        string attachSourcePath = attachRootJson.GetProperty("sourcePath").GetString()!;
        JsonElement attachSourceInventory = attachInventory.GetProperty("capturedSourceFiles").EnumerateArray()
            .Single(f => f.GetProperty("relativePath").GetString() == attachSourcePath);
        JsonElement attachSourceBytesRow = attachCaptured.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == attachSourceInventory.GetProperty("path").GetString());
        byte[] attachSourceBytes = Convert.FromBase64String(attachSourceBytesRow.GetProperty("bytes").GetString()!);
        string attachSourceText = Encoding.UTF8.GetString(attachSourceBytes);
        int attachStart = attachRootJson.GetProperty("declarationStart").GetInt32();
        int attachLength = attachRootJson.GetProperty("declarationLength").GetInt32();
        byte[] attachDeclarationBytes = Encoding.UTF8.GetBytes(attachSourceText.Substring(attachStart, attachLength));
        string attachModule = attachRootJson.GetProperty("moduleName").GetString()!;
        string attachHwirId = attachRootJson.GetProperty("designArtifactId").GetString()!;
        string attachHwirSha = attachRootJson.GetProperty("designArtifactSha256").GetString()!;
        JsonElement attachMappings = attachRootJson.GetProperty("sourceHwirMappings");
        JsonElement attachModuleMap = attachMappings.EnumerateArray().Single(m =>
            m.GetProperty("hwirElementKind").GetString() == "module" && m.GetProperty("hwirElementId").GetString() == attachModule);
        JsonElement attachDriveMap = attachMappings.EnumerateArray().Single(m =>
            m.GetProperty("hwirElementKind").GetString() == "node" && m.GetProperty("hwirElementId").GetString()!.EndsWith(":out_driver", StringComparison.Ordinal));
        string attachHwirPath = ArtifactPath(attachHwirId);
        string attachHwirText = await File.ReadAllTextAsync(attachHwirPath);
        using JsonDocument attachHwirDoc = JsonDocument.Parse(attachHwirText);
        JsonElement attachModuleDoc = attachHwirDoc.RootElement.GetProperty("modules").EnumerateArray()
            .Single(m => m.GetProperty("id").GetString() == attachModule);
        JsonElement attachDriver = attachModuleDoc.GetProperty("nodes").EnumerateArray()
            .Single(n => n.GetProperty("kind").GetString() == "drive" && n.GetProperty("outputPort").GetString() == "result");
        string attachDriverId = attachModule + ":" + attachDriver.GetProperty("id").GetString();
        string attachRtlText = Encoding.UTF8.GetString(attachRtlBytes);
        var attachInputs = System.Text.RegularExpressions.Regex.Matches(attachRtlText,
            @"^\s*input\s+(?:signed\s+)?\[(\d+):0\]\s+([A-Za-z_][A-Za-z0-9_$]*)", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => new { sourceName = m.Groups[2].Value, port = m.Groups[2].Value,
                width = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + 1, signedness = "unsigned" }).ToArray();
        Check(attachInputs.Length > 0, "attach fixture must select actual candidate RTL inputs");
        string attachCapturedId = atomicReceipt.GetProperty("capturedSources").GetProperty("artifactId").GetString()!;
        string attachCapturedSha = atomicReceipt.GetProperty("capturedSources").GetProperty("sha256").GetString()!;
        string attachHwirValidatorDigest = attachRootJson.GetProperty("validatorDigest").GetString()!;
        string attachSourceSha = attachRootJson.GetProperty("sourceSha256").GetString()!;
        string attachSymbolIdentity = attachRootJson.GetProperty("symbolIdentitySha256").GetString()!;
        string attachSymbol = attachModuleMap.GetProperty("sourceSymbol").GetString()!;
        string attachIndexSha = Sha(designIndexBytes);
        string attachEvidencePath = Path.Combine(Path.GetTempPath(), "cw-hls-rtl-lineage-" + Guid.NewGuid().ToString("N") + ".json");
        string attachOutput = Path.Combine(Path.GetTempPath(), "cw-hls-rtl-lineage-pub-" + Guid.NewGuid().ToString("N"));
        string attachRejectedOutput = Path.Combine(Path.GetTempPath(), "cw-hls-rtl-lineage-rejected-" + Guid.NewGuid().ToString("N"));
        byte[] attachEvidenceBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-source-hwir-rtl-evidence/v1", status = "Verified", qualification = "CandidateOnly",
            requestSha256 = atomicReceipt.GetProperty("requestSha256").GetString(), captureSha256 = atomicReceipt.GetProperty("captureSha256").GetString(),
            producerImageSha256 = atomicReceipt.GetProperty("producerImageSha256").GetString(),
            producerSourceSnapshotSha256 = atomicReceipt.GetProperty("producerSourceSnapshotSha256").GetString(),
            snapshotSha256 = atomicReceipt.GetProperty("snapshotSha256").GetString(), companionSha256 = atomicReceipt.GetProperty("companionSha256").GetString(), rootId = attachRoot,
            source = new { artifactId = attachCapturedId, artifactSha256 = attachCapturedSha, path = attachSourcePath, sha256 = attachSourceSha,
                declarationStart = attachStart, declarationLength = attachLength, declarationSha256 = Sha(attachDeclarationBytes),
                symbolIdentitySha256 = attachSymbolIdentity, symbol = attachSymbol,
                parameters = attachInputs.Select((p, i) => new { name = p.sourceName, type = "System.UInt32", hwirPort = p.port, rtlPort = p.port }).ToArray(),
                returnType = "System.UInt32", hwirOutputPort = "result", rtlOutputPort = "result" },
            hwir = new { artifactId = attachHwirId, artifactSha256 = attachHwirSha, validatorDigest = attachHwirValidatorDigest,
                module = attachModule, outputDriverId = attachDriverId, outputValueNodeId = "n0003",
                sourceMappingArtifactId = "csharp-hls-design-index", sourceMappingSha256 = attachIndexSha,
                inputPorts = attachInputs.Select(p => new { name = p.port, width = p.width, signedness = "unsigned" }).ToArray(),
                outputPort = new { name = "result", width = 8, signedness = "unsigned" } },
            rtl = new { artifactId = attachRtlPin.GetProperty("artifactId").GetString(), artifactSha256 = attachRtlPin.GetProperty("sha256").GetString(),
                module = attachModule, inputs = attachInputs, output = new { sourceName = "result", port = "result", width = 8, signedness = "unsigned" } },
            verifier = new { name = "CWINT05-fixture", version = "v1", scriptSha256 = new string('a', 64), pythonVersion = "fixture" },
            equivalence = new { relation = "canonical-HWIR-output-to-selected-RTL-output", status = "PASS", inputDomain = "fixture",
                tool = new { name = "fixture", version = "v1", binarySha256 = new string('b', 64) },
                referenceSha256 = new string('c', 64), harnessSha256 = new string('d', 64), proofLogSha256 = new string('e', 64), positiveLogSha256 = new string('e', 64),
                mutant = new { status = "DETECTED", description = "fixture mutant", counterexample = "fixture", verifyExitCode = 1,
                    positiveLogSha256 = new string('e', 64), negativeLogSha256 = new string('f', 64) },
                files = new[] { new { path = "positive.log", sha256 = new string('e', 64) } } },
            artifactPins = new[] {
                new { name = "request", sha256 = atomicReceipt.GetProperty("requestSha256").GetString() },
                new { name = "capture", sha256 = atomicReceipt.GetProperty("captureSha256").GetString() },
                new { name = "producer-image", sha256 = atomicReceipt.GetProperty("producerImageSha256").GetString() },
                new { name = "producer-source-snapshot", sha256 = atomicReceipt.GetProperty("producerSourceSnapshotSha256").GetString() },
                new { name = "snapshot", sha256 = atomicReceipt.GetProperty("snapshotSha256").GetString() },
                new { name = "companion", sha256 = atomicReceipt.GetProperty("companionSha256").GetString() },
                new { name = "source", sha256 = attachSourceSha }, new { name = "canonical-hwir", sha256 = attachHwirSha },
                new { name = "rtl", sha256 = attachRtlPin.GetProperty("sha256").GetString() }, new { name = "source-mapping-index", sha256 = attachIndexSha } }
        });
        var finiteProofFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["candidate-rtl.sv"] = Encoding.UTF8.GetBytes("module m; assign result = value[7:0]; endmodule\n"),
            ["canonical-hwir.json"] = Encoding.UTF8.GetBytes("{\"schemaVersion\":\"hwir/v0.1\"}"),
            ["source-expected.mem"] = new byte[262144],
            ["hwir-expected.mem"] = new byte[262144],
            ["tb.sv"] = Encoding.UTF8.GetBytes("module tb; endmodule\n"),
            ["source-hwir.log"] = Encoding.UTF8.GetBytes("PASS 65536/65536 values\n"),
            ["hwir-rtl.log"] = Encoding.UTF8.GetBytes("PASS 65536/65536 values\n"),
            ["rtl-mutant.sv"] = Encoding.UTF8.GetBytes("module m; assign result = value[6:0]; endmodule\n"),
            ["rtl-mutant.log"] = Encoding.UTF8.GetBytes("DETECTED at 0x0080\n"),
            ["verify-exhaustive.ps1"] = Encoding.UTF8.GetBytes("# independently pinned verifier fixture\n")
        };
        JsonArray finiteProofRows = new();
        foreach ((string name, byte[] bytes) in finiteProofFiles)
            finiteProofRows.Add(new JsonObject { ["path"] = name, ["sha256"] = Sha(bytes) });
        JsonObject finiteProofEvidence = new()
        {
            ["rtl"] = new JsonObject { ["artifactSha256"] = Sha(finiteProofFiles["candidate-rtl.sv"]) },
            ["hwir"] = new JsonObject { ["artifactSha256"] = Sha(finiteProofFiles["canonical-hwir.json"]) },
            ["verifier"] = new JsonObject { ["scriptSha256"] = Sha(finiteProofFiles["verify-exhaustive.ps1"]) },
            ["equivalence"] = new JsonObject
            {
                ["sourceToHwir"] = new JsonObject { ["logSha256"] = Sha(finiteProofFiles["source-hwir.log"]) },
                ["hwirToRtl"] = new JsonObject { ["logSha256"] = Sha(finiteProofFiles["hwir-rtl.log"]) },
                ["mutant"] = new JsonObject { ["negativeLogSha256"] = Sha(finiteProofFiles["rtl-mutant.log"]) },
                ["files"] = finiteProofRows
            }
        };
        CSharpHlsAttachRtlLineageCommand.ValidateFiniteUInt16ProofArtifacts(finiteProofEvidence, finiteProofFiles);
        Check(true, "finite UInt16 source→HWIR→RTL proof contract must accept complete byte-identical positive vectors and a detected width mutant");
        finiteProofFiles["hwir-expected.mem"][0] = 1;
        bool finiteVectorMismatchRefused = false;
        try { CSharpHlsAttachRtlLineageCommand.ValidateFiniteUInt16ProofArtifacts(finiteProofEvidence, finiteProofFiles); }
        catch (InvalidDataException) { finiteVectorMismatchRefused = true; }
        Check(finiteVectorMismatchRefused,
            "finite UInt16 source→HWIR→RTL proof contract must refuse a single mismatched HWIR reference vector");

        // A signed verifier receipt is a separate trust layer: it binds the exact external route,
        // source/HWIR/RTL, verifier/tool and both positive plus negative result digests.
        using (ECDsa verifierKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            byte[] verifierPublicPem = Encoding.UTF8.GetBytes(verifierKey.ExportSubjectPublicKeyInfoPem());
            string verifierKeyId = "cwint05-independent-verifier-v1";
            CSharpHlsVerifierAttestationBindingV1 verifierBinding = new(
                new string('1', 64), new string('2', 64), new string('3', 64), new string('4', 64),
                new string('5', 64), new string('6', 64), new string('7', 64), new string('8', 64),
                new string('9', 64), new string('a', 64), new string('b', 64), new string('c', 64),
                new string('d', 64), 65536, "PASS");
            CSharpHlsVerifierAttestationV1 signedVerifierReceipt = CSharpHlsVerifierAttestationV1Codec.Sign(
                verifierKeyId, verifierKey.ExportPkcs8PrivateKeyPem(), verifierBinding, DateTimeOffset.UtcNow);
            byte[] signedVerifierBytes = CSharpHlsVerifierAttestationV1Codec.SerializeCanonical(signedVerifierReceipt);
            bool signedVerifierAccepted = CSharpHlsVerifierAttestationV1Codec.VerifyBound(
                CSharpHlsVerifierAttestationV1Codec.Read(signedVerifierBytes), verifierKeyId, verifierPublicPem,
                Sha(verifierPublicPem), verifierBinding, DateTimeOffset.UtcNow);
            CSharpHlsVerifierAttestationBindingV1 alteredVerifierBinding = verifierBinding with { RtlSha256 = new string('e', 64) };
            bool alteredVerifierRtlRefused = !CSharpHlsVerifierAttestationV1Codec.VerifyBound(
                CSharpHlsVerifierAttestationV1Codec.Read(signedVerifierBytes), verifierKeyId, verifierPublicPem,
                Sha(verifierPublicPem), alteredVerifierBinding, DateTimeOffset.UtcNow);
            using ECDsa forgedVerifierKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            byte[] forgedKeyPem = Encoding.UTF8.GetBytes(forgedVerifierKey.ExportSubjectPublicKeyInfoPem());
            bool wrongVerifierKeyRefused = !CSharpHlsVerifierAttestationV1Codec.VerifyBound(
                CSharpHlsVerifierAttestationV1Codec.Read(signedVerifierBytes), verifierKeyId, forgedKeyPem,
                Sha(forgedKeyPem), verifierBinding, DateTimeOffset.UtcNow);
            Check(signedVerifierAccepted && alteredVerifierRtlRefused && wrongVerifierKeyRefused,
                "signed independent-verifier receipt must admit exact pins and refuse altered RTL binding or an untrusted key");
        }
        await File.WriteAllBytesAsync(attachEvidencePath, attachEvidenceBytes);
        byte[] beforeAttachPublication = await File.ReadAllBytesAsync(acceptedPointerPath);
        int lineageAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", attachEvidencePath, "--output", attachOutput]);
        Check(lineageAttachExit == 2 && !Directory.Exists(attachOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must refuse unsigned legacy evidence before mapping and preserve the v5 publication bytes");
        JsonObject badSignatureEvidence = JsonNode.Parse(attachEvidenceBytes)!.AsObject();
        badSignatureEvidence["source"]!["parameters"]![0]!["type"] = "System.Int32";
        string badSignatureEvidencePath = attachEvidencePath + ".bad-signature.json";
        string badSignatureOutput = attachOutput + "-bad-signature";
        await File.WriteAllBytesAsync(badSignatureEvidencePath, JsonSerializer.SerializeToUtf8Bytes(badSignatureEvidence));
        int badSignatureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", badSignatureEvidencePath, "--output", badSignatureOutput]);
        Check(badSignatureExit == 2 && !Directory.Exists(badSignatureOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must refuse unsigned v1 evidence before accepting parameter claims or creating output");
        JsonObject badReturnEvidence = JsonNode.Parse(attachEvidenceBytes)!.AsObject();
        badReturnEvidence["source"]!["returnType"] = "System.Int32";
        string badReturnEvidencePath = attachEvidencePath + ".bad-return.json";
        string badReturnOutput = attachOutput + "-bad-return";
        await File.WriteAllBytesAsync(badReturnEvidencePath, JsonSerializer.SerializeToUtf8Bytes(badReturnEvidence));
        int badReturnExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", badReturnEvidencePath, "--output", badReturnOutput]);
        Check(badReturnExit == 2 && !Directory.Exists(badReturnOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must refuse unsigned v1 evidence before accepting return claims or creating output");
        JsonObject badSymbolEvidence = JsonNode.Parse(attachEvidenceBytes)!.AsObject();
        badSymbolEvidence["source"]!["symbol"] = "DifferentContainingType." + attachSymbol.Split('.').Last();
        string badSymbolEvidencePath = attachEvidencePath + ".bad-symbol.json";
        string badSymbolOutput = attachOutput + "-bad-symbol";
        await File.WriteAllBytesAsync(badSymbolEvidencePath, JsonSerializer.SerializeToUtf8Bytes(badSymbolEvidence));
        int badSymbolExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", badSymbolEvidencePath, "--output", badSymbolOutput]);
        Check(badSymbolExit == 2 && !Directory.Exists(badSymbolOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must refuse unsigned v1 evidence before accepting source-symbol claims or creating output");
        JsonObject badRtlPortEvidence = JsonNode.Parse(attachEvidenceBytes)!.AsObject();
        badRtlPortEvidence["source"]!["parameters"]![0]!["rtlPort"] = "missing_input";
        badRtlPortEvidence["rtl"]!["inputs"]![0]!["port"] = "missing_input";
        string badRtlPortEvidencePath = attachEvidencePath + ".bad-rtl-port.json";
        string badRtlPortOutput = attachOutput + "-bad-rtl-port";
        await File.WriteAllBytesAsync(badRtlPortEvidencePath, JsonSerializer.SerializeToUtf8Bytes(badRtlPortEvidence));
        int badRtlPortExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", badRtlPortEvidencePath, "--output", badRtlPortOutput]);
        Check(badRtlPortExit == 2 && !Directory.Exists(badRtlPortOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must refuse unsigned v1 evidence before accepting RTL endpoint claims or creating output");
        JsonObject badAttachEvidence = JsonNode.Parse(attachEvidenceBytes)!.AsObject();
        badAttachEvidence["requestSha256"] = new string('0', 64);
        string badAttachEvidencePath = attachEvidencePath + ".bad.json";
        await File.WriteAllBytesAsync(badAttachEvidencePath, JsonSerializer.SerializeToUtf8Bytes(badAttachEvidence));
        int badAttachExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", badAttachEvidencePath, "--output", attachRejectedOutput]);
        Check(badAttachExit == 2 && !Directory.Exists(attachRejectedOutput) &&
              (await File.ReadAllBytesAsync(acceptedPointerPath)).SequenceEqual(beforeAttachPublication),
            "attach-rtl-lineage must reject an evidence request pin mismatch before creating output or changing the v5 publication");
        Directory.CreateDirectory(attachRejectedOutput);
        int existingAttachDestinationExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", acceptedPointerPath,
            "--evidence", attachEvidencePath, "--output", attachRejectedOutput]);
        Check(existingAttachDestinationExit == 2 && Directory.GetFileSystemEntries(attachRejectedOutput).Length == 0,
            "attach-rtl-lineage must refuse an existing destination before writing");
        Directory.Delete(attachRejectedOutput);

        string collisionRoot = Path.Combine(Path.GetTempPath(), "cw-hls-rtl-lineage-collision-" + Guid.NewGuid().ToString("N"));
        string collisionOutput = collisionRoot + "-output";
        Directory.CreateDirectory(Path.Combine(collisionRoot, "one"));
        Directory.CreateDirectory(Path.Combine(collisionRoot, "two"));
        byte[] collisionPayload = Encoding.UTF8.GetBytes("bounded collision fixture");
        string firstCollisionFile = Path.Combine(collisionRoot, "one", "shared.bin");
        string secondCollisionFile = Path.Combine(collisionRoot, "two", "shared.bin");
        await File.WriteAllBytesAsync(firstCollisionFile, collisionPayload);
        await File.WriteAllBytesAsync(secondCollisionFile, collisionPayload);
        JsonArray collisionRows = new()
        {
            new JsonObject { ["id"] = "first", ["kind"] = "fixture", ["relativePath"] = "one/shared.bin", ["sha256"] = Sha(collisionPayload), ["byteLength"] = collisionPayload.Length },
            new JsonObject { ["id"] = "second", ["kind"] = "fixture", ["relativePath"] = "two/shared.bin", ["sha256"] = Sha(collisionPayload), ["byteLength"] = collisionPayload.Length }
        };
        string collisionManifest = Path.Combine(collisionRoot, "studio.project.json");
        await File.WriteAllBytesAsync(collisionManifest, JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = "cwstudio.project/v1", artifacts = collisionRows }));
        int collisionExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "attach-rtl-lineage", "--publication", collisionManifest,
            "--evidence", Path.Combine(collisionRoot, "missing-evidence.json"), "--output", collisionOutput]);
        Check(collisionExit == 2 && !Directory.Exists(collisionOutput),
            "attach-rtl-lineage must reject distinct artifact paths that collide in the output snapshot");
        Directory.Delete(collisionRoot, recursive: true);

        Check(CircuitWeave.Cli.CSharpHlsAttachRtlLineageCommand.IsBoundedArtifactTotal(8, 2, 10) &&
              CircuitWeave.Cli.CSharpHlsAttachRtlLineageCommand.IsBoundedArtifactTotal(0, 0, 0) &&
              !CircuitWeave.Cli.CSharpHlsAttachRtlLineageCommand.IsBoundedArtifactTotal(8, 3, 10) &&
              !CircuitWeave.Cli.CSharpHlsAttachRtlLineageCommand.IsBoundedArtifactTotal(long.MaxValue, 1, long.MaxValue) &&
              !CircuitWeave.Cli.CSharpHlsAttachRtlLineageCommand.IsBoundedArtifactTotal(-1, 0, 10),
            "attach-rtl-lineage aggregate artifact budget must accept its exact bound and refuse overflow/negative totals");

        File.Delete(attachEvidencePath); File.Delete(badAttachEvidencePath); File.Delete(badSignatureEvidencePath); File.Delete(badReturnEvidencePath);
        File.Delete(badSymbolEvidencePath); File.Delete(badRtlPortEvidencePath);
    }
    Check(CircuitWeave.Cli.CSharpHlsProduceCommand.TryFindUniqueResultAssignment(
              "module AddWord(input logic [7:0] a, output logic [7:0] result);\nassign result = a;\nendmodule\n",
              out string uniqueModule, out int uniqueLine, out int uniqueColumn) &&
          uniqueModule == "AddWord" && uniqueLine == 2 && uniqueColumn == 1 &&
          !CircuitWeave.Cli.CSharpHlsProduceCommand.TryFindUniqueResultAssignment(
              "module AddWord(input logic [7:0] a, output logic [7:0] result);\nassign result = a;\nassign result = a;\nendmodule\n",
              out _, out _, out _),
        "bounded RTL assignment locator must accept one result assignment and refuse duplicate assignments");
    Check(designIndex.DefaultRootId == "hls-smoke-add" && designIndex.SnapshotSha256 == legacyRequestDigest &&
          designIndex.CompanionSha256 == Sha(legacyMultiRootCompanionSource) && designIndex.Roots.Count == 9 &&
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
    Check(rtlRootEntries.All(r => r.RtlStatus == "NotRun" && r.RtlCode == "CWHLS2105" &&
            r.RtlArtifactId is null && r.RtlArtifactSha256 is null) &&
          rtlRootEntries.All(r => artifacts.EnumerateArray().Any(a => a.GetProperty("id").GetString() == r.DesignArtifactId &&
              a.GetProperty("kind").GetString() == "hardwareIr" && a.GetProperty("sha256").GetString() == r.DesignArtifactSha256)),
        "every accepted root must retain validated HWIR while pinned firtool alone leaves RTL explicitly NotRun");
    CSharpHlsDesignIndexEntryV1 addDesignIndex = designIndex.Roots.Single(r => r.RootId == "hls-smoke-add");
    string helperTextForMapping = Encoding.UTF8.GetString(helperSource);
    CSharpHlsSourceHwirMappingV1 helperMapping = addDesignIndex.SourceHwirMappings.Single(m =>
        m.SourcePath == "helper.cs" && m.SourceSymbol == "HlsSmoke.Helper.Add");
    CSharpHlsSourceHwirMappingV1 primaryMapping = addDesignIndex.SourceHwirMappings.First(m =>
        m.SourceRole == "Primary" && m.SourcePath == addDesignIndex.SourcePath);
    CSharpHlsSourceHwirRootIdentityV1 selectedRootIdentity = new(
        addDesignIndex.SourcePath!, addDesignIndex.SourceSha256!,
        addDesignIndex.DeclarationStart!.Value, addDesignIndex.DeclarationLength!.Value,
        primaryMapping.SourceSymbol, addDesignIndex.SymbolIdentitySha256!);
    string positionFixture = "α😀x\r\nnext";
    Check(CSharpHlsSourcePositionV1.At(positionFixture, 3) == (1, 4) &&
          CSharpHlsSourcePositionV1.At(positionFixture, 6) == (2, 1) &&
          CSharpHlsSourcePositionV1.Matches(positionFixture, 3, 1, 4) &&
          !CSharpHlsSourcePositionV1.Matches(positionFixture, 3, 1, 5),
        "source position contract must use Roslyn UTF-16 columns and handle CRLF while rejecting a coordinate mismatch");
    Check(helperMapping.SourceSha256 == Sha(helperSource) &&
          helperMapping.SourceSpanSha256 == Sha(Encoding.UTF8.GetBytes(helperTextForMapping.Substring(
              helperMapping.SourceSpanStart, helperMapping.SourceSpanLength))) &&
          CSharpHlsSourcePositionV1.Matches(helperTextForMapping, helperMapping.SourceSpanStart,
              helperMapping.SourceLine, helperMapping.SourceColumn) &&
          !CSharpHlsSourcePositionV1.Matches(helperTextForMapping, helperMapping.SourceSpanStart,
              helperMapping.SourceLine + 1, helperMapping.SourceColumn) &&
          helperMapping.SourceRole == "DependencyBody" && helperMapping.HwirElementKind == "node" &&
          helperMapping.HwirElementId.StartsWith("hls_add:", StringComparison.Ordinal) &&
          helperMapping.CanonicalHwirSha256 == addDesignIndex.CanonicalHwirSha256 &&
          helperMapping.CanonicalHwirSha256 != addDesignIndex.ValidatorDigest,
        "source-to-HWIR index must bind the exact helper span SHA to a canonical node and leave RTL mapping separate");
    JsonElement addHwirArtifact = artifacts.EnumerateArray().Single(artifact =>
        artifact.GetProperty("id").GetString() == addDesignIndex.DesignArtifactId);
    byte[] addCanonicalHwirBytes = await File.ReadAllBytesAsync(Path.Combine(publicationWorkspace,
        addHwirArtifact.GetProperty("relativePath").GetString()!));
    Dictionary<string, (byte[] Bytes, string AssemblyName)> mappingSourceBytes = new(StringComparer.Ordinal)
    {
        ["logic.cs"] = (positiveSource, "HlsSmoke"),
        ["helper.cs"] = (helperSource, "HlsSmoke")
    };
    var validatedSourceHwirMappings = CSharpHlsSourceHwirMappingValidatorV1.Validate(
        addDesignIndex.SourceHwirMappings, addDesignIndex.SourceHwirMappingsOmitted,
        addCanonicalHwirBytes, addDesignIndex.CanonicalHwirSha256!, mappingSourceBytes, selectedRootIdentity);
    Check(validatedSourceHwirMappings.Status == "Partial" &&
          validatedSourceHwirMappings.Rows.Length == addDesignIndex.SourceHwirMappings.Count &&
          validatedSourceHwirMappings.Rows.Any(mapping => mapping == helperMapping),
        "source-to-HWIR rows must resolve to one serialized HWIR endpoint with matching origin and captured span bytes");
    CSharpHlsSourceHwirMappingV1[] missingEndpointRows = addDesignIndex.SourceHwirMappings.Select(mapping =>
        mapping == helperMapping ? mapping with { HwirElementId = mapping.HwirElementId + ":missing" } : mapping).ToArray();
    var missingEndpointResult = CSharpHlsSourceHwirMappingValidatorV1.Validate(missingEndpointRows,
        addDesignIndex.SourceHwirMappingsOmitted, addCanonicalHwirBytes,
        addDesignIndex.CanonicalHwirSha256!, mappingSourceBytes, selectedRootIdentity);
    Check(missingEndpointResult.Status == "Unmapped" && missingEndpointResult.Rows.Length == 0,
        "source-to-HWIR mapping must fail closed when its canonical element ID is absent");
    CSharpHlsSourceHwirRootIdentityV1 dependencyRootIdentity = new(
        helperMapping.SourcePath, helperMapping.SourceSha256,
        helperMapping.SourceSpanStart, helperMapping.SourceSpanLength,
        helperMapping.SourceSymbol, helperMapping.SourceIdentitySha256);
    var primaryRootMismatchResult = CSharpHlsSourceHwirMappingValidatorV1.Validate(
        addDesignIndex.SourceHwirMappings, addDesignIndex.SourceHwirMappingsOmitted,
        addCanonicalHwirBytes, addDesignIndex.CanonicalHwirSha256!, mappingSourceBytes, dependencyRootIdentity);
    Check(primaryRootMismatchResult.Status == "Unmapped" && primaryRootMismatchResult.Rows.Length == 0,
        "source-to-HWIR Primary rows must fail closed when selected-root identity is rebound to a valid dependency origin");
    CSharpHlsSourceHwirMappingV1[] badSpanHashRows = addDesignIndex.SourceHwirMappings.Select(mapping =>
        mapping == helperMapping ? mapping with { SourceSpanSha256 = new string('0', 64) } : mapping).ToArray();
    var badSpanHashResult = CSharpHlsSourceHwirMappingValidatorV1.Validate(badSpanHashRows,
        addDesignIndex.SourceHwirMappingsOmitted, addCanonicalHwirBytes,
        addDesignIndex.CanonicalHwirSha256!, mappingSourceBytes, selectedRootIdentity);
    Check(badSpanHashResult.Status == "Unmapped" && badSpanHashResult.Rows.Length == 0,
        "source-to-HWIR mapping must fail closed when captured source span bytes do not match the pinned span SHA");
    CSharpHlsSourceHwirMappingV1[] outOfRangeSpanRows = addDesignIndex.SourceHwirMappings.Select(mapping =>
        mapping == helperMapping ? mapping with { SourceSpanLength = int.MaxValue } : mapping).ToArray();
    var outOfRangeSpanResult = CSharpHlsSourceHwirMappingValidatorV1.Validate(outOfRangeSpanRows,
        addDesignIndex.SourceHwirMappingsOmitted, addCanonicalHwirBytes,
        addDesignIndex.CanonicalHwirSha256!, mappingSourceBytes, selectedRootIdentity);
    Check(outOfRangeSpanResult.Status == "Unmapped" && outOfRangeSpanResult.Rows.Length == 0,
        "source-to-HWIR mapping must fail closed when a source span exceeds the captured text");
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
    JsonElement sourceCaptureVerification = sourceInventory.RootElement.GetProperty("captureVerification");
    Check(sourceCaptureVerification.GetProperty("rootProject").GetString() == "not-captured" &&
          sourceCaptureVerification.GetProperty("sourceCaptureSha256").ValueKind == JsonValueKind.Null &&
          sourceCaptureVerification.GetProperty("semanticReportSha256").GetString() ==
              producerOutput.RootElement.GetProperty("snapshotDigest").GetString() &&
          sourceCaptureVerification.GetProperty("projectGraphSha256").GetString()?.Length == 64 &&
          sourceCaptureVerification.GetProperty("projectGraphSha256").GetString() !=
              sourceCaptureVerification.GetProperty("semanticReportSha256").GetString(),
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
    Check(sourceClassification.SnapshotSha256 == legacyRequestDigest &&
          sourceClassification.CompanionSha256 == Sha(legacyMultiRootCompanionSource) &&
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
    {
        File.WriteAllText(Path.Combine(publicationWorkspace, "stdout.json"), retainedPublicationStdout ?? "",
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        string? copyTo = Environment.GetEnvironmentVariable("CW_CSHARP_HLS_PUBLICATION_COPY_TO");
        if (!string.IsNullOrWhiteSpace(copyTo))
        {
            if (Directory.Exists(copyTo) || File.Exists(copyTo))
                throw new IOException("Requested retained C# HLS publication destination must be new.");
            Directory.CreateDirectory(copyTo);
            foreach (string file in Directory.EnumerateFiles(publicationWorkspace, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(publicationWorkspace, file);
                string destination = Path.Combine(copyTo, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
            }
        }
        Console.WriteLine("KEPT C# HLS publication: " + Path.Combine(publicationWorkspace, "studio.project.json"));
    }
    else Directory.Delete(publicationWorkspace, true);
}
string zeroObservationRequestPath = Path.Combine(Path.GetTempPath(), "cw-hls-zero-observation-" + Guid.NewGuid().ToString("N") + ".json");
string zeroObservationWorkspace = Path.Combine(Path.GetTempPath(), "cw-hls-zero-observation-publish-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(zeroObservationWorkspace);
string receiptCaptureSha256 = new string('c', 64);
CSharpHlsRequestResultV2 zeroObservationRequestRead = CSharpHlsRequestReaderV2.Read(
    zeroOutputRequest, Sha(zeroOutputRequest));
Check(zeroObservationRequestRead.Status == "Refused" && zeroObservationRequestRead.Code == "CWHLS1017",
    "structural-only zero-output request must remain refused before producer execution");
byte[] producerIdentityRequest = CSharpHlsRequestReaderV2.SerializeCanonical(positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity,
    CaptureSha256 = receiptCaptureSha256
});
Check(CSharpHlsRequestReaderV2.Read(producerIdentityRequest, Sha(producerIdentityRequest)).Status == "Ready",
    "request v10 must pin the originating capture digest for a supported producer request");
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
    Check(zeroOutputExit == 0 && zeroOutputReceipt.GetProperty("generatorObservations").GetArrayLength() == 0 &&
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
byte[] charSource = Encoding.UTF8.GetBytes(
    "namespace HlsCharSmoke { public static class Logic { public static char Echo(byte ignored) => 'A'; } }");
var charInputs = new PinnedRoslynCandidateInputs("char.cs", "HlsCharSmoke",
    [("char.cs", charSource, Sha(charSource))], metadataRows);
string charDigest = charInputs.ComputeInputsDigest(hlsToolchain);
int charDeclarationStart = Encoding.UTF8.GetString(charSource).IndexOf("public static char Echo", StringComparison.Ordinal);
int charDeclarationLength = Encoding.UTF8.GetString(charSource).IndexOf(';', charDeclarationStart) - charDeclarationStart + 1;
var charCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, charDigest,
    [new("hls-char-echo", "HlsCharSmoke", "char.cs", Sha(charSource), charDeclarationStart, charDeclarationLength,
        "HlsCharSmoke.Logic", "Echo", "method", 0, ["System.Byte"], "System.Char",
        "hls_char_echo", "hls-char-echo", 16, "unsigned", "wrap", 0, 1)]);
byte[] charCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(charCompanion);
var charResolution = CSharpHlsCompanionResolverV1.Resolve(charCompanionBytes, charDigest,
    "https://example.invalid/cw-hls-char-smoke", "0123456789abcdef0123456789abcdef01234567", charInputs, hlsToolchain);
HardwareBindingEntry charBinding = charResolution.Bindings.Single();
var charFrontend = new BoundedRoslynHardwareFrontend(charInputs).Extract(
    charInputs.CreateRequest(hlsToolchain, "HlsCharSmoke.Logic.Echo(System.Byte):System.Char"), charBinding);
Check(charResolution.Status == "Resolved" && charFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      charFrontend.CandidateDesign?.Modules.Single().Nodes.OfType<HwConstantNode>().Single().BitPattern ==
          "0000000001000001",
    "char literal lowering must preserve one UTF-16 code unit as an unsigned 16-bit constant");
byte[] getHighSource = Encoding.UTF8.GetBytes(
    "namespace HlsGetHighSmoke { public static class Logic { " +
    "public static byte GetHigh(int value) => (byte)((value >> 8) & 0xff); " +
    "public static byte CheckedGetHigh(int value) => checked((byte)((value >> 8) & 0xff)); " +
    "} }");
string getHighText = Encoding.UTF8.GetString(getHighSource);
var getHighInputs = new PinnedRoslynCandidateInputs("get-high.cs", "HlsGetHighSmoke",
    [("get-high.cs", getHighSource, Sha(getHighSource))], metadataRows);
string getHighDigest = getHighInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 GetHighBinding(string member) =>
    new("hls-get-high-" + member.ToLowerInvariant(), "HlsGetHighSmoke", "get-high.cs", Sha(getHighSource),
        getHighText.IndexOf("public static byte " + member, StringComparison.Ordinal),
        getHighText.IndexOf(';', getHighText.IndexOf("public static byte " + member, StringComparison.Ordinal)) -
            getHighText.IndexOf("public static byte " + member, StringComparison.Ordinal) + 1,
        "HlsGetHighSmoke.Logic", member, "method", 0, ["System.Int32"], "System.Byte",
        "hls_get_high_" + member.ToLowerInvariant(), "hls-get-high-" + member.ToLowerInvariant(),
        8, "unsigned", "wrap", 0, 1);
var getHighCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, getHighDigest,
    [GetHighBinding("GetHigh"), GetHighBinding("CheckedGetHigh")]);
var getHighResolution = CSharpHlsCompanionResolverV1.Resolve(
    CSharpHlsCompanionSchemas.SerializeCanonical(getHighCompanion), getHighDigest,
    "https://example.invalid/cw-hls-get-high-smoke", "0123456789abcdef0123456789abcdef01234567",
    getHighInputs, hlsToolchain);
HardwareBindingEntry getHighBinding = getHighResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-get-high-gethigh");
var getHighFrontend = new BoundedRoslynHardwareFrontend(getHighInputs).Extract(getHighInputs.CreateRequest(
    hlsToolchain, "HlsGetHighSmoke.Logic.GetHigh(System.Int32):System.Byte"), getHighBinding);
HwNode[] getHighNodes = getHighFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
Check(getHighResolution.Status == "Resolved" && getHighFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      getHighNodes.OfType<HwOperationNode>().Any(node => node.Opcode == "ashr32_mask5" &&
          node.ResultType.Width == 32 && node.ResultType.Signedness == HwSignedness.Unsigned) &&
      getHighNodes.OfType<HwOperationNode>().Any(node => node.Opcode == "trunc" && node.ResultType.Width == 8) &&
      new[] { int.MinValue, -1, -257, -256, -1_000_000, 0, 255, 256, 0x12345678, int.MaxValue }
          .All(value => unchecked((byte)((value >> 8) & 0xff)) == unchecked((byte)((uint)value >> 8))),
    $"GetHigh must lower signed Int32 arithmetic shift before unchecked narrowing; negative inputs distinguish ashr from lshr: verdict={getHighFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", getHighFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
HardwareBindingEntry checkedGetHighBinding = getHighResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-get-high-checkedgethigh");
var checkedGetHighFrontend = new BoundedRoslynHardwareFrontend(getHighInputs).Extract(getHighInputs.CreateRequest(
    hlsToolchain, "HlsGetHighSmoke.Logic.CheckedGetHigh(System.Int32):System.Byte"), checkedGetHighBinding);
Check(checkedGetHighFrontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      checkedGetHighFrontend.CandidateDesign is null &&
      checkedGetHighFrontend.Admission.Diagnostics.Any(diagnostic => diagnostic.Code == "HWR0404"),
    "checked byte narrowing in GetHigh must refuse instead of inheriting unchecked wrap semantics");
byte[] getHighU16Source = Encoding.UTF8.GetBytes(
    "namespace HlsGetHighU16Smoke { public static class Logic { " +
    "public static byte GetHigh(ushort value) => (byte)((value >> 8) & 0xff); " +
    "public static byte CheckedGetHigh(ushort value) => checked((byte)((value >> 8) & 0xff)); " +
    "} }");
string getHighU16Text = Encoding.UTF8.GetString(getHighU16Source);
var getHighU16Inputs = new PinnedRoslynCandidateInputs("get-high-u16.cs", "HlsGetHighU16Smoke",
    [("get-high-u16.cs", getHighU16Source, Sha(getHighU16Source))], metadataRows);
string getHighU16Digest = getHighU16Inputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 GetHighU16Binding(string member) =>
    new("hls-get-high-u16-" + member.ToLowerInvariant(), "HlsGetHighU16Smoke", "get-high-u16.cs",
        Sha(getHighU16Source),
        getHighU16Text.IndexOf("public static byte " + member, StringComparison.Ordinal),
        getHighU16Text.IndexOf(';', getHighU16Text.IndexOf("public static byte " + member, StringComparison.Ordinal)) -
            getHighU16Text.IndexOf("public static byte " + member, StringComparison.Ordinal) + 1,
        "HlsGetHighU16Smoke.Logic", member, "method", 0, ["System.UInt16"], "System.Byte",
        "hls_get_high_u16_" + member.ToLowerInvariant(), "hls-get-high-u16-" + member.ToLowerInvariant(),
        8, "unsigned", "wrap", 0, 1);
var getHighU16Companion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, getHighU16Digest,
    [GetHighU16Binding("GetHigh"), GetHighU16Binding("CheckedGetHigh")]);
var getHighU16Resolution = CSharpHlsCompanionResolverV1.Resolve(
    CSharpHlsCompanionSchemas.SerializeCanonical(getHighU16Companion), getHighU16Digest,
    "https://example.invalid/cw-hls-get-high-u16-smoke", "0123456789abcdef0123456789abcdef01234567",
    getHighU16Inputs, hlsToolchain);
HardwareBindingEntry getHighU16Binding = getHighU16Resolution.Bindings.Single(binding =>
    binding.BindingId == "hls-get-high-u16-gethigh");
var getHighU16Frontend = new BoundedRoslynHardwareFrontend(getHighU16Inputs).Extract(
    getHighU16Inputs.CreateRequest(hlsToolchain,
        "HlsGetHighU16Smoke.Logic.GetHigh(System.UInt16):System.Byte"), getHighU16Binding);
HwModule? getHighU16Module = getHighU16Frontend.CandidateDesign?.Modules.SingleOrDefault();
HwNode[] getHighU16Nodes = getHighU16Module?.Nodes.ToArray() ?? [];
HwOperationNode[] getHighU16Ops = getHighU16Nodes.OfType<HwOperationNode>().ToArray();
HwConstantNode[] getHighU16Constants = getHighU16Nodes.OfType<HwConstantNode>().ToArray();
HwOperationNode? getHighU16ZeroExtend = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "zext" && node.Operands.SequenceEqual(["value"]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Unsigned));
HwOperationNode? getHighU16PromotionBitcast = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "bitcast" && getHighU16ZeroExtend is not null &&
    node.Operands.SequenceEqual([getHighU16ZeroExtend.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Signed));
HwOperationNode? getHighU16ShiftInputBitcast = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "bitcast" && getHighU16PromotionBitcast is not null &&
    node.Operands.SequenceEqual([getHighU16PromotionBitcast.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Unsigned));
HwConstantNode? getHighU16ShiftAmount = getHighU16Constants.SingleOrDefault(node =>
    node.BitPattern == "00000000000000000000000000001000" &&
    node.Type == new HwBitVectorType(32, HwSignedness.Signed));
HwOperationNode? getHighU16ShiftAmountBitcast = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "bitcast" && getHighU16ShiftAmount is not null &&
    node.Operands.SequenceEqual([getHighU16ShiftAmount.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Unsigned));
HwOperationNode? getHighU16Shift = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "ashr32_mask5" && getHighU16ShiftInputBitcast is not null &&
    getHighU16ShiftAmountBitcast is not null &&
    node.Operands.SequenceEqual([getHighU16ShiftInputBitcast.Id, getHighU16ShiftAmountBitcast.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Unsigned));
HwOperationNode? getHighU16ShiftResultBitcast = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "bitcast" && getHighU16Shift is not null &&
    node.Operands.SequenceEqual([getHighU16Shift.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Signed));
HwConstantNode? getHighU16Mask = getHighU16Constants.SingleOrDefault(node =>
    node.BitPattern == "00000000000000000000000011111111" &&
    node.Type == new HwBitVectorType(32, HwSignedness.Signed));
HwOperationNode? getHighU16And = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "and" && getHighU16ShiftResultBitcast is not null && getHighU16Mask is not null &&
    node.Operands.SequenceEqual([getHighU16ShiftResultBitcast.Id, getHighU16Mask.Id]) &&
    node.ResultType == new HwBitVectorType(32, HwSignedness.Signed));
HwOperationNode? getHighU16Truncate = getHighU16Ops.SingleOrDefault(node =>
    node.Opcode == "trunc" && getHighU16And is not null &&
    node.Operands.SequenceEqual([getHighU16And.Id]) &&
    node.ResultType == new HwBitVectorType(8, HwSignedness.Unsigned));
bool getHighU16ShapeMatches = getHighU16Module is not null &&
    getHighU16Module.Ports.Any(port => port.Name == "value" && port.Direction == HwPortDirection.Input &&
        port.Type == new HwBitVectorType(16, HwSignedness.Unsigned)) &&
    getHighU16Module.Ports.Any(port => port.Name == "result" && port.Direction == HwPortDirection.Output &&
        port.Type == new HwBitVectorType(8, HwSignedness.Unsigned)) &&
    getHighU16Module.Contract is { Kind: HwModuleKind.Combinational, Reset: null, Memory: null,
        Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None,
        Timing: { LatencyCycles: 0, InitiationInterval: 1, ClockDomain: null } } &&
    getHighU16Module.Instances.Count == 0 &&
    getHighU16Nodes.All(node => node is HwOperationNode or HwConstantNode or HwOutputDriveNode) &&
    getHighU16Nodes.OfType<HwOutputDriveNode>().Count() == 1 &&
    getHighU16Ops.Length == 8 && getHighU16Constants.Length == 2 &&
    getHighU16Ops.All(node => node.Overflow == HwOverflowMode.Wrap && node.Faults == HwFaultSemantics.None) &&
    getHighU16ZeroExtend is not null && getHighU16PromotionBitcast is not null &&
    getHighU16ShiftInputBitcast is not null && getHighU16ShiftAmountBitcast is not null &&
    getHighU16Shift is not null && getHighU16ShiftResultBitcast is not null &&
    getHighU16And is not null && getHighU16Truncate is not null;
var getHighU16Values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal);
byte EvaluateGetHighU16(ushort input)
{
    HwModule module = getHighU16Module ?? throw new InvalidOperationException("GetHigh(ushort) candidate module is missing.");
    getHighU16Values.Clear();
    getHighU16Values["value"] = new(new HwBitVectorType(16, HwSignedness.Unsigned), input);
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                getHighU16Values[constant.Id] = new(constant.Type, Convert.ToUInt32(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
                getHighU16Values[operation.Id] = HwScalarReferenceEvaluator.Evaluate(operation,
                    operation.Operands.Select(id => getHighU16Values[id]).ToArray());
                break;
            case HwOutputDriveNode:
                break;
            default:
                throw new InvalidOperationException($"Unexpected GetHigh(ushort) node kind {node.GetType().Name}.");
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return (byte)getHighU16Values[output.Value].Bits;
}
bool getHighU16OracleMatchesAllInputs = Enumerable.Range(ushort.MinValue, ushort.MaxValue + 1)
    .All(raw =>
    {
        ushort value = (ushort)raw;
        byte source = (byte)((value >> 8) & 0xff);
        byte independent = (byte)(((uint)value >> 8) & 0xff);
        return source == independent && EvaluateGetHighU16(value) == source;
    });
string getHighU16ActualShape = string.Join("; ", getHighU16Nodes.Select(node => node switch
{
    HwOperationNode operation => $"op:{operation.Opcode}:{operation.Id}({string.Join(',', operation.Operands)}):{operation.ResultType}",
    HwConstantNode constant => $"const:{constant.Id}={constant.BitPattern}:{constant.Type}",
    HwOutputDriveNode output => $"out:{output.OutputPort}={output.Value}",
    _ => node.GetType().Name
}));
Check(getHighU16Resolution.Status == "Resolved" &&
      getHighU16Frontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      getHighU16ShapeMatches && getHighU16OracleMatchesAllInputs,
    $"GetHigh(ushort) must model C# small-integral promotion as u16 zero-extension then signed Int32 arithmetic shift and byte truncation over all UInt16 inputs: verdict={getHighU16Frontend.Admission.Verdict}, shape={getHighU16ShapeMatches}, oracle={getHighU16OracleMatchesAllInputs}, actualNodes={getHighU16ActualShape}, diagnostics={string.Join(" | ", getHighU16Frontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
HardwareBindingEntry checkedGetHighU16Binding = getHighU16Resolution.Bindings.Single(binding =>
    binding.BindingId == "hls-get-high-u16-checkedgethigh");
var checkedGetHighU16Frontend = new BoundedRoslynHardwareFrontend(getHighU16Inputs).Extract(
    getHighU16Inputs.CreateRequest(hlsToolchain,
        "HlsGetHighU16Smoke.Logic.CheckedGetHigh(System.UInt16):System.Byte"), checkedGetHighU16Binding);
Check(checkedGetHighU16Frontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      checkedGetHighU16Frontend.CandidateDesign is null &&
      checkedGetHighU16Frontend.Admission.Diagnostics.Any(diagnostic => diagnostic.Code == "HWR0404"),
    "checked byte narrowing in GetHigh(ushort) must refuse instead of silently adopting wrap semantics");
byte[] promotionSource = Encoding.UTF8.GetBytes(
    "namespace HlsPromotionSmoke { public static class Logic { " +
    "public static int AddByteAndInt(byte a, int b) => unchecked(a + b); " +
    "public static int CheckedAddByteAndInt(byte a, int b) => checked(a + b); " +
    "} }");
string promotionText = Encoding.UTF8.GetString(promotionSource);
var promotionInputs = new PinnedRoslynCandidateInputs("promotion.cs", "HlsPromotionSmoke",
    [("promotion.cs", promotionSource, Sha(promotionSource))], metadataRows);
string promotionDigest = promotionInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 PromotionBinding(string member) =>
    new("hls-promotion-" + member.ToLowerInvariant(), "HlsPromotionSmoke", "promotion.cs", Sha(promotionSource),
        promotionText.IndexOf("public static int " + member, StringComparison.Ordinal),
        promotionText.IndexOf(';', promotionText.IndexOf("public static int " + member, StringComparison.Ordinal)) -
            promotionText.IndexOf("public static int " + member, StringComparison.Ordinal) + 1,
        "HlsPromotionSmoke.Logic", member, "method", 0, ["System.Byte", "System.Int32"], "System.Int32",
        "hls_promotion_" + member.ToLowerInvariant(), "hls-promotion-" + member.ToLowerInvariant(),
        32, "signed", "wrap", 0, 1);
var promotionCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, promotionDigest,
    [PromotionBinding("AddByteAndInt"), PromotionBinding("CheckedAddByteAndInt")]);
byte[] promotionCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(promotionCompanion);
var promotionResolution = CSharpHlsCompanionResolverV1.Resolve(promotionCompanionBytes, promotionDigest,
    "https://example.invalid/cw-hls-promotion-smoke", "0123456789abcdef0123456789abcdef01234567",
    promotionInputs, hlsToolchain);
HardwareBindingEntry promotionBinding = promotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-promotion-addbyteandint");
var promotionFrontend = new BoundedRoslynHardwareFrontend(promotionInputs).Extract(promotionInputs.CreateRequest(
    hlsToolchain, "HlsPromotionSmoke.Logic.AddByteAndInt(System.Byte,System.Int32):System.Int32"), promotionBinding);
HwNode[] promotionNodes = promotionFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode? promotionZeroExtend = promotionNodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Opcode == "zext");
HwOperationNode? promotionBitcast = promotionNodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Opcode == "bitcast");
HwOperationNode? promotionAdd = promotionNodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Opcode == "add");
Check(promotionResolution.Status == "Resolved" && promotionFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      promotionZeroExtend is { Operands.Count: 1, ResultType.Width: 32, ResultType.Signedness: HwSignedness.Unsigned } &&
      promotionZeroExtend.Operands[0] == "a" &&
      promotionBitcast is { Operands.Count: 1, ResultType.Width: 32, ResultType.Signedness: HwSignedness.Signed } &&
      promotionBitcast.Operands[0] == promotionZeroExtend.Id &&
      promotionAdd is { Operands.Count: 2, ResultType.Width: 32, ResultType.Signedness: HwSignedness.Signed,
          Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } &&
      promotionAdd.Operands.SequenceEqual([promotionBitcast.Id, "b"], StringComparer.Ordinal) &&
      unchecked((int)byte.MaxValue + int.MaxValue) == int.MinValue + 254,
    $"unchecked byte + int must follow C# numeric promotion (u8 zero-extended then bitcast to signed i32) and wrap on i32 overflow: verdict={promotionFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", promotionFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
HardwareBindingEntry checkedPromotionBinding = promotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-promotion-checkedaddbyteandint");
var checkedPromotionFrontend = new BoundedRoslynHardwareFrontend(promotionInputs).Extract(promotionInputs.CreateRequest(
    hlsToolchain, "HlsPromotionSmoke.Logic.CheckedAddByteAndInt(System.Byte,System.Int32):System.Int32"),
    checkedPromotionBinding);
Check(checkedPromotionFrontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      checkedPromotionFrontend.CandidateDesign is null &&
      checkedPromotionFrontend.Admission.Diagnostics.Any(d => d.Code == "HWR0405"),
    "checked byte-to-int addition must fail closed with HWR0405 rather than inherit unchecked wrap lowering");
byte[] mixedLongPromotionSource = Encoding.UTF8.GetBytes(
    "namespace HlsMixedLongPromotionSmoke { public static class Logic { " +
    "public static long AddLongAndUInt(long a, uint b) => unchecked(a + b); " +
    "public static long CheckedAddLongAndUInt(long a, uint b) => checked(a + b); " +
    "} }");
string mixedLongPromotionText = Encoding.UTF8.GetString(mixedLongPromotionSource);
var mixedLongPromotionInputs = new PinnedRoslynCandidateInputs("mixed-long-promotion.cs", "HlsMixedLongPromotionSmoke",
    [("mixed-long-promotion.cs", mixedLongPromotionSource, Sha(mixedLongPromotionSource))], metadataRows);
string mixedLongPromotionDigest = mixedLongPromotionInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 MixedLongPromotionBinding(string member) =>
    new("hls-mixed-long-promotion-" + member.ToLowerInvariant(), "HlsMixedLongPromotionSmoke",
        "mixed-long-promotion.cs", Sha(mixedLongPromotionSource),
        mixedLongPromotionText.IndexOf("public static long " + member, StringComparison.Ordinal),
        mixedLongPromotionText.IndexOf(';', mixedLongPromotionText.IndexOf("public static long " + member,
            StringComparison.Ordinal)) -
            mixedLongPromotionText.IndexOf("public static long " + member, StringComparison.Ordinal) + 1,
        "HlsMixedLongPromotionSmoke.Logic", member, "method", 0,
        ["System.Int64", "System.UInt32"], "System.Int64",
        "hls_mixed_long_promotion_" + member.ToLowerInvariant(),
        "hls-mixed-long-promotion-" + member.ToLowerInvariant(), 64, "signed", "wrap", 0, 1);
var mixedLongPromotionCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, mixedLongPromotionDigest,
    [MixedLongPromotionBinding("AddLongAndUInt"), MixedLongPromotionBinding("CheckedAddLongAndUInt")]);
byte[] mixedLongPromotionCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(mixedLongPromotionCompanion);
var mixedLongPromotionResolution = CSharpHlsCompanionResolverV1.Resolve(mixedLongPromotionCompanionBytes,
    mixedLongPromotionDigest, "https://example.invalid/cw-hls-mixed-long-promotion-smoke",
    "0123456789abcdef0123456789abcdef01234567", mixedLongPromotionInputs, hlsToolchain);
HardwareBindingEntry mixedLongPromotionBinding = mixedLongPromotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-mixed-long-promotion-addlonganduint");
var mixedLongPromotionFrontend = new BoundedRoslynHardwareFrontend(mixedLongPromotionInputs).Extract(
    mixedLongPromotionInputs.CreateRequest(hlsToolchain,
        "HlsMixedLongPromotionSmoke.Logic.AddLongAndUInt(System.Int64,System.UInt32):System.Int64"),
    mixedLongPromotionBinding);
HwNode[] mixedLongPromotionNodes = mixedLongPromotionFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode? mixedLongZeroExtend = mixedLongPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "zext");
HwOperationNode? mixedLongBitcast = mixedLongPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "bitcast");
HwOperationNode? mixedLongAdd = mixedLongPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "add");
Check(mixedLongPromotionResolution.Status == "Resolved" &&
      mixedLongPromotionFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      mixedLongZeroExtend is { Operands.Count: 1, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Unsigned } && mixedLongZeroExtend.Operands[0] == "b" &&
      mixedLongBitcast is { Operands.Count: 1, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Signed } && mixedLongBitcast.Operands[0] == mixedLongZeroExtend.Id &&
      mixedLongAdd is { Operands.Count: 2, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Signed, Overflow: HwOverflowMode.Wrap,
          Faults: HwFaultSemantics.None } &&
      mixedLongAdd.Operands.SequenceEqual(["a", mixedLongBitcast.Id], StringComparer.Ordinal) &&
      unchecked(long.MaxValue + 1u) == long.MinValue,
    $"unchecked long + uint must promote uint to unsigned i64 bits then signed i64 and wrap on overflow: verdict={mixedLongPromotionFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", mixedLongPromotionFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
HardwareBindingEntry checkedMixedLongPromotionBinding = mixedLongPromotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-mixed-long-promotion-checkedaddlonganduint");
var checkedMixedLongPromotionFrontend = new BoundedRoslynHardwareFrontend(mixedLongPromotionInputs).Extract(
    mixedLongPromotionInputs.CreateRequest(hlsToolchain,
        "HlsMixedLongPromotionSmoke.Logic.CheckedAddLongAndUInt(System.Int64,System.UInt32):System.Int64"),
    checkedMixedLongPromotionBinding);
Check(checkedMixedLongPromotionFrontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      checkedMixedLongPromotionFrontend.CandidateDesign is null &&
      checkedMixedLongPromotionFrontend.Admission.Diagnostics.Any(d => d.Code == "HWR0405"),
    "checked long-plus-uint addition must fail closed with HWR0405 rather than inherit unchecked wrap lowering");
byte[] mixedIntPromotionSource = Encoding.UTF8.GetBytes(
    "namespace HlsMixedIntPromotionSmoke { public static class Logic { " +
    "public static long AddIntAndUInt(int a, uint b) => unchecked(a + b); " +
    "public static long CheckedAddIntAndUInt(int a, uint b) => checked(a + b); " +
    "} }");
string mixedIntPromotionText = Encoding.UTF8.GetString(mixedIntPromotionSource);
var mixedIntPromotionInputs = new PinnedRoslynCandidateInputs("mixed-int-promotion.cs", "HlsMixedIntPromotionSmoke",
    [("mixed-int-promotion.cs", mixedIntPromotionSource, Sha(mixedIntPromotionSource))], metadataRows);
string mixedIntPromotionDigest = mixedIntPromotionInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 MixedIntPromotionBinding(string member) =>
    new("hls-mixed-int-promotion-" + member.ToLowerInvariant(), "HlsMixedIntPromotionSmoke",
        "mixed-int-promotion.cs", Sha(mixedIntPromotionSource),
        mixedIntPromotionText.IndexOf("public static long " + member, StringComparison.Ordinal),
        mixedIntPromotionText.IndexOf(';', mixedIntPromotionText.IndexOf("public static long " + member,
            StringComparison.Ordinal)) -
            mixedIntPromotionText.IndexOf("public static long " + member, StringComparison.Ordinal) + 1,
        "HlsMixedIntPromotionSmoke.Logic", member, "method", 0,
        ["System.Int32", "System.UInt32"], "System.Int64",
        "hls_mixed_int_promotion_" + member.ToLowerInvariant(),
        "hls-mixed-int-promotion-" + member.ToLowerInvariant(), 64, "signed", "wrap", 0, 1);
var mixedIntPromotionCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, mixedIntPromotionDigest,
    [MixedIntPromotionBinding("AddIntAndUInt"), MixedIntPromotionBinding("CheckedAddIntAndUInt")]);
byte[] mixedIntPromotionCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(mixedIntPromotionCompanion);
var mixedIntPromotionResolution = CSharpHlsCompanionResolverV1.Resolve(mixedIntPromotionCompanionBytes,
    mixedIntPromotionDigest, "https://example.invalid/cw-hls-mixed-int-promotion-smoke",
    "0123456789abcdef0123456789abcdef01234567", mixedIntPromotionInputs, hlsToolchain);
HardwareBindingEntry mixedIntPromotionBinding = mixedIntPromotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-mixed-int-promotion-addintanduint");
var mixedIntPromotionFrontend = new BoundedRoslynHardwareFrontend(mixedIntPromotionInputs).Extract(
    mixedIntPromotionInputs.CreateRequest(hlsToolchain,
        "HlsMixedIntPromotionSmoke.Logic.AddIntAndUInt(System.Int32,System.UInt32):System.Int64"),
    mixedIntPromotionBinding);
HwNode[] mixedIntPromotionNodes = mixedIntPromotionFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode? mixedIntSignExtend = mixedIntPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "sext");
HwOperationNode? mixedIntZeroExtend = mixedIntPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "zext");
HwOperationNode? mixedIntBitcast = mixedIntPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "bitcast");
HwOperationNode? mixedIntAdd = mixedIntPromotionNodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "add");
Check(mixedIntPromotionResolution.Status == "Resolved" &&
      mixedIntPromotionFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      mixedIntSignExtend is { Operands.Count: 1, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Signed } && mixedIntSignExtend.Operands[0] == "a" &&
      mixedIntZeroExtend is { Operands.Count: 1, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Unsigned } && mixedIntZeroExtend.Operands[0] == "b" &&
      mixedIntBitcast is { Operands.Count: 1, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Signed } && mixedIntBitcast.Operands[0] == mixedIntZeroExtend.Id &&
      mixedIntAdd is { Operands.Count: 2, ResultType.Width: 64,
          ResultType.Signedness: HwSignedness.Signed, Overflow: HwOverflowMode.Wrap,
          Faults: HwFaultSemantics.None } &&
      mixedIntAdd.Operands.SequenceEqual([mixedIntSignExtend.Id, mixedIntBitcast.Id], StringComparer.Ordinal) &&
      unchecked((long)int.MinValue + uint.MaxValue) == 2_147_483_647L &&
      unchecked((long)int.MaxValue + uint.MaxValue) == 6_442_450_942L,
    $"unchecked int + uint must sign-extend i32 and zero-extend u32 before signed i64 wrap-add: verdict={mixedIntPromotionFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", mixedIntPromotionFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
HardwareBindingEntry checkedMixedIntPromotionBinding = mixedIntPromotionResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-mixed-int-promotion-checkedaddintanduint");
var checkedMixedIntPromotionFrontend = new BoundedRoslynHardwareFrontend(mixedIntPromotionInputs).Extract(
    mixedIntPromotionInputs.CreateRequest(hlsToolchain,
        "HlsMixedIntPromotionSmoke.Logic.CheckedAddIntAndUInt(System.Int32,System.UInt32):System.Int64"),
    checkedMixedIntPromotionBinding);
Check(checkedMixedIntPromotionFrontend.Admission.Verdict == HwAdmissionVerdict.Refused &&
      checkedMixedIntPromotionFrontend.CandidateDesign is null &&
      checkedMixedIntPromotionFrontend.Admission.Diagnostics.Any(d => d.Code == "HWR0405"),
    "checked int-plus-uint addition must fail closed with HWR0405 rather than inherit unchecked promotion");
byte[] ifReturnSource = Encoding.UTF8.GetBytes(
    "namespace HlsIfSmoke { public static class Logic { " +
    "public static uint Select(uint a, uint b) { if (a < b) return a; else return b; } " +
    "public static uint MissingElse(uint a, uint b, bool choose) { if (choose) return a; return b; } " +
    "public static uint ContinueAfterIf(uint a, uint b, bool choose) { if (choose) return a; else return b; return a; } " +
    "public static uint Nested(uint a, uint b, uint c) { if (a < b) { if (b < c) return a; else return b; } else return c; } " +
    "public static uint DepthThree(uint a, uint b, uint c, uint d) { if (a < b) { if (b < c) { if (c < d) return a; else return b; } else return c; } else return d; } " +
    "public static uint MissingLeafElse(uint a, uint b, uint c) { if (a < b) { if (b < c) return a; return b; } else return c; } " +
    "public static uint SideEffectBranch(uint a, uint b, bool choose) { if (choose) return SideEffect(a); else return b; } " +
    "private static uint counter; private static uint SideEffect(uint value) { counter = counter + 1; return value; } " +
    "} }");
string ifReturnText = Encoding.UTF8.GetString(ifReturnSource);
var ifReturnInputs = new PinnedRoslynCandidateInputs("if-return.cs", "HlsIfSmoke",
    [("if-return.cs", ifReturnSource, Sha(ifReturnSource))], metadataRows);
string ifReturnDigest = ifReturnInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 IfReturnBinding(string member, string[] parameterTypes)
{
    int start = ifReturnText.IndexOf("public static uint " + member, StringComparison.Ordinal);
    int openBrace = ifReturnText.IndexOf('{', start);
    int depth = 0, closeBrace = -1;
    for (int i = openBrace; i < ifReturnText.Length; i++)
    {
        if (ifReturnText[i] == '{') depth++;
        else if (ifReturnText[i] == '}' && --depth == 0) { closeBrace = i; break; }
    }
    return new("hls-if-" + member.ToLowerInvariant(), "HlsIfSmoke", "if-return.cs", Sha(ifReturnSource),
        start, closeBrace - start + 1, "HlsIfSmoke.Logic", member, "method", 0, parameterTypes,
        "System.UInt32", "hls_if_" + member.ToLowerInvariant(), "hls-if-" + member.ToLowerInvariant(),
        32, "unsigned", "wrap", 0, 1);
}
var ifReturnCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, ifReturnDigest,
    [IfReturnBinding("Select", ["System.UInt32", "System.UInt32"]),
     IfReturnBinding("MissingElse", ["System.UInt32", "System.UInt32", "System.Boolean"]),
     IfReturnBinding("ContinueAfterIf", ["System.UInt32", "System.UInt32", "System.Boolean"]),
     IfReturnBinding("Nested", ["System.UInt32", "System.UInt32", "System.UInt32"]),
     IfReturnBinding("DepthThree", ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"]),
     IfReturnBinding("MissingLeafElse", ["System.UInt32", "System.UInt32", "System.UInt32"]),
     IfReturnBinding("SideEffectBranch", ["System.UInt32", "System.UInt32", "System.Boolean"])]);
byte[] ifReturnCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(ifReturnCompanion);
var ifReturnResolution = CSharpHlsCompanionResolverV1.Resolve(ifReturnCompanionBytes, ifReturnDigest,
    "https://example.invalid/cw-hls-if-return-smoke", "0123456789abcdef0123456789abcdef01234567",
    ifReturnInputs, hlsToolchain);
HardwareBindingEntry ifReturnBinding = ifReturnResolution.Bindings.Single(binding => binding.BindingId == "hls-if-select");
var ifReturnFrontend = new BoundedRoslynHardwareFrontend(ifReturnInputs).Extract(
    ifReturnInputs.CreateRequest(hlsToolchain,
        "HlsIfSmoke.Logic.Select(System.UInt32,System.UInt32):System.UInt32"), ifReturnBinding);
HwOperationNode? ifMux = ifReturnFrontend.CandidateDesign?.Modules.Single().Nodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "mux");
HwModule ifReturnModule = ifReturnFrontend.CandidateDesign!.Modules.Single();
HwOperationNode? ifComparison = ifReturnModule.Nodes.OfType<HwOperationNode>().SingleOrDefault(node =>
    node.Opcode == "lt_unsigned" && node.Operands.SequenceEqual(new[] { "a", "b" }, StringComparer.Ordinal));
var ifReturnValues = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal);
uint EvaluateIfReturn(uint a, uint b)
{
    ifReturnValues.Clear();
    ifReturnValues["a"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), a);
    ifReturnValues["b"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), b);
    foreach (HwNode node in ifReturnModule.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                ifReturnValues[constant.Id] = new(constant.Type, Convert.ToUInt32(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
                if (operation.Opcode == "lt_unsigned")
                {
                    HwScalarValue left = ifReturnValues[operation.Operands[0]];
                    HwScalarValue right = ifReturnValues[operation.Operands[1]];
                    ifReturnValues[operation.Id] = new(operation.ResultType,
                        left.Bits < right.Bits ? System.Numerics.BigInteger.One : System.Numerics.BigInteger.Zero);
                }
                else if (operation.Opcode == "mux")
                {
                    HwScalarValue condition = ifReturnValues[operation.Operands[0]];
                    ifReturnValues[operation.Id] = new(operation.ResultType,
                        ifReturnValues[operation.Operands[condition.Bits.IsZero ? 2 : 1]].Bits);
                }
                else ifReturnValues[operation.Id] = HwScalarReferenceEvaluator.Evaluate(operation,
                    operation.Operands.Select(id => ifReturnValues[id]).ToArray());
                break;
        }
    }
    HwOutputDriveNode output = ifReturnModule.Nodes.OfType<HwOutputDriveNode>().Single();
    return checked((uint)ifReturnValues[output.Value].Bits);
}
uint[] ifReturnSamples = [0, 1, 2, 255, 256, 0x7fffffff, 0x80000000, uint.MaxValue];
bool ifReturnOracleMatches = ifReturnSamples.All(a => ifReturnSamples.All(b =>
    EvaluateIfReturn(a, b) == (a < b ? a : b)));
Check(ifReturnResolution.Status == "Resolved" && ifReturnFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      ifMux is { Operands.Count: 3 } &&
      new[] { ifMux.Operands[1], ifMux.Operands[2] }.Order(StringComparer.Ordinal)
          .SequenceEqual(new[] { "a", "b" }, StringComparer.Ordinal) &&
      ifComparison is not null && ifReturnOracleMatches,
    $"bounded if/else direct returns must lower uint comparison and two pure return expressions to an unsigned mux: comparison={ifComparison is not null}, oracle={ifReturnOracleMatches}, nodes={string.Join("; ", ifReturnModule.Nodes.Select(node => node switch { HwOperationNode op => $"op:{op.Opcode}({string.Join(',', op.Operands)}):{op.ResultType}", HwConstantNode c => $"const:{c.BitPattern}:{c.Type}", HwOutputDriveNode drive => $"out:{drive.OutputPort}={drive.Value}", _ => node.GetType().Name }))}");
HardwareBindingEntry missingElseBinding = ifReturnResolution.Bindings.Single(binding => binding.BindingId == "hls-if-missingelse");
var missingElseFrontend = new BoundedRoslynHardwareFrontend(ifReturnInputs).Extract(
    ifReturnInputs.CreateRequest(hlsToolchain,
        "HlsIfSmoke.Logic.MissingElse(System.UInt32,System.UInt32,System.Boolean):System.UInt32"), missingElseBinding);
HwOperationNode? missingElseMux = missingElseFrontend.CandidateDesign?.Modules.Single().Nodes.OfType<HwOperationNode>()
    .SingleOrDefault(node => node.Opcode == "mux");
HwValidationResult? missingElseValidation = missingElseFrontend.CandidateDesign is null
    ? null : new ScalarCombinationalHardwareIrValidator().Validate(missingElseFrontend.CandidateDesign);
bool missingElseOracleMatches = missingElseFrontend.CandidateDesign is { Modules.Count: 1 } missingElseDesign &&
    new uint[] { 0, 1, 0x7fffffff, 0x80000000, uint.MaxValue }.All(a =>
        new uint[] { 0, 1, 0x7fffffff, 0x80000000, uint.MaxValue }.All(b =>
            new[] { false, true }.All(choose => EvaluateMissingElse(missingElseDesign.Modules[0], a, b, choose) ==
                (choose ? a : b))));
string missingElseNodeSummary = string.Join("; ", missingElseFrontend.CandidateDesign?.Modules.Single().Nodes
    .Select(node => node is HwOperationNode operation
        ? $"op:{operation.Opcode}({string.Join(',', operation.Operands)})"
        : node.ToString()) ?? []);
uint EvaluateMissingElse(HwModule module, uint a, uint b, bool choose)
{
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        ["a"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), a),
        ["b"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), b),
        ["choose"] = new(new HwBitVectorType(1, HwSignedness.Unsigned), choose ? 1 : 0)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values[constant.Id] = new(constant.Type, Convert.ToUInt32(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
                HwScalarValue[] operands = operation.Operands.Select(id => values[id]).ToArray();
                values[operation.Id] = operation.Opcode == "mux"
                    ? new(operation.ResultType, values[operation.Operands[operands[0].Bits.IsZero ? 2 : 1]].Bits)
                    : HwScalarReferenceEvaluator.Evaluate(operation, operands);
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return checked((uint)values[output.Value].Bits);
}
Check(missingElseFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      missingElseFrontend.Admission.Symbol is { Member: "MissingElse", ParameterTypes.Count: 3 } &&
      missingElseFrontend.SourceMaps.Any(source => source.Member == "MissingElse" && source.Path == "if-return.cs") &&
      missingElseValidation is { Accepted: true, Validated: not null } &&
      missingElseMux is { Operands.Count: 3 } && missingElseOracleMatches,
    "conditional return with a following fallback return must produce validated mux HWIR and preserve its exact source identity/map; " +
    $"admission={missingElseFrontend.Admission.Verdict}, symbol={missingElseFrontend.Admission.Symbol?.Member ?? "<none>"}, " +
    $"validation={missingElseValidation?.Accepted.ToString() ?? "<none>"}, " +
    $"oracle={missingElseOracleMatches}, " +
    $"sourceMap={missingElseFrontend.SourceMaps.Any(source => source.Member == "MissingElse" && source.Path == "if-return.cs")}, " +
    $"nodes={missingElseNodeSummary}");
HardwareBindingEntry nestedBinding = ifReturnResolution.Bindings.Single(binding => binding.BindingId == "hls-if-nested");
var nestedFrontend = new BoundedRoslynHardwareFrontend(ifReturnInputs).Extract(
    ifReturnInputs.CreateRequest(hlsToolchain,
        "HlsIfSmoke.Logic.Nested(System.UInt32,System.UInt32,System.UInt32):System.UInt32"), nestedBinding);
HwOperationNode[] nestedMuxes = nestedFrontend.CandidateDesign?.Modules.Single().Nodes.OfType<HwOperationNode>()
    .Where(node => node.Opcode == "mux").ToArray() ?? [];
HwModule? nestedModule = nestedFrontend.CandidateDesign?.Modules.Single();
bool nestedOracleMatches = nestedModule is not null &&
    new uint[] { 0, 1, 2, uint.MaxValue }.All(a => new uint[] { 0, 1, 2, uint.MaxValue }.All(b =>
        new uint[] { 0, 1, 2, uint.MaxValue }.All(c => EvaluateNested(a, b, c) ==
            (a < b ? (b < c ? a : b) : c))));
uint EvaluateNested(uint a, uint b, uint c) => EvaluateCfgUint(nestedModule!, a, b, c);
uint EvaluateCfgUint(HwModule module, uint a, uint b, uint c)
{
    var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
    {
        ["a"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), a),
        ["b"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), b),
        ["c"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), c)
    };
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values[constant.Id] = new(constant.Type, Convert.ToUInt32(constant.BitPattern, 2));
                break;
            case HwOperationNode operation:
                HwScalarValue[] operands = operation.Operands.Select(id => values[id]).ToArray();
                values[operation.Id] = operation.Opcode switch
                {
                    "lt_unsigned" => new(operation.ResultType,
                        operands[0].Bits < operands[1].Bits ? System.Numerics.BigInteger.One : System.Numerics.BigInteger.Zero),
                    "mux" => new(operation.ResultType,
                        values[operation.Operands[operands[0].Bits.IsZero ? 2 : 1]].Bits),
                    _ => HwScalarReferenceEvaluator.Evaluate(operation, operands)
                };
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return checked((uint)values[output.Value].Bits);
}
HwValidationResult? nestedValidation = nestedFrontend.CandidateDesign is null
    ? null : new ScalarCombinationalHardwareIrValidator().Validate(nestedFrontend.CandidateDesign);
string nestedNodeSummary = string.Join("; ", nestedModule?.Nodes.Select(node => node is HwOperationNode operation
    ? $"op:{operation.Opcode}({string.Join(',', operation.Operands)})"
    : node.ToString()) ?? []);
Check(nestedFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      nestedFrontend.Admission.Symbol is { Member: "Nested" } &&
      nestedFrontend.SourceMaps.Any(source => source.Member == "Nested" && source.Path == "if-return.cs") &&
      nestedMuxes.Length == 2 && nestedMuxes.All(mux => mux.Operands.Count == 3) &&
      nestedValidation is { Accepted: true, Validated: not null } && nestedOracleMatches,
    "depth-two nested if/else must preserve compiled behavior through validated nested muxes; " +
    $"admission={nestedFrontend.Admission.Verdict}, symbol={nestedFrontend.Admission.Symbol?.Member ?? "<none>"}, " +
    $"validation={nestedValidation?.Accepted.ToString() ?? "<none>"}, oracle={nestedOracleMatches}, nodes={nestedNodeSummary}");
foreach ((string member, string selector) in new[]
         { ("ContinueAfterIf", "HlsIfSmoke.Logic.ContinueAfterIf(System.UInt32,System.UInt32,System.Boolean):System.UInt32"),
           ("MissingLeafElse", "HlsIfSmoke.Logic.MissingLeafElse(System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
           ("SideEffectBranch", "HlsIfSmoke.Logic.SideEffectBranch(System.UInt32,System.UInt32,System.Boolean):System.UInt32") })
{
    HardwareBindingEntry refusalBinding = ifReturnResolution.Bindings.Single(binding => binding.BindingId ==
        "hls-if-" + member.ToLowerInvariant());
    var refusal = new BoundedRoslynHardwareFrontend(ifReturnInputs).Extract(
        ifReturnInputs.CreateRequest(hlsToolchain, selector), refusalBinding);
    if (member == "MissingLeafElse" && refusal.CandidateDesign is { Modules.Count: 1 } leafDesign)
    {
        HwModule leafModule = leafDesign.Modules[0];
        HwValidationResult leafValidation = new ScalarCombinationalHardwareIrValidator().Validate(leafDesign);
        bool leafOracleMatches = new uint[] { 0, 1, 2, uint.MaxValue }.All(a =>
            new uint[] { 0, 1, 2, uint.MaxValue }.All(b =>
                new uint[] { 0, 1, 2, uint.MaxValue }.All(c => EvaluateCfgUint(leafModule, a, b, c) ==
                    (a < b ? (b < c ? a : b) : c))));
        Check(refusal.Admission.Verdict == HwAdmissionVerdict.Admitted &&
              refusal.Admission.Symbol is { Member: "MissingLeafElse" } &&
              refusal.SourceMaps.Any(source => source.Member == "MissingLeafElse" && source.Path == "if-return.cs") &&
              leafValidation is { Accepted: true, Validated: not null } && leafOracleMatches,
            "nested fallback return must either be refused or produce validated, source-mapped HWIR matching the compiled transition; " +
            $"admission={refusal.Admission.Verdict}, validation={leafValidation.Accepted}, oracle={leafOracleMatches}");
        Console.WriteLine("DiagnosticOnly nested fallback return PASS; oracle=64; admission=validated/source-mapped.");
        continue;
    }
    Check(refusal.Admission.Verdict == HwAdmissionVerdict.Refused && refusal.CandidateDesign is null,
        "bounded if/else lowering must refuse a missing else or continuation after the control-flow diamond: " + member +
        $"; admission={refusal.Admission.Verdict}, symbol={refusal.Admission.Symbol?.Member ?? "<none>"}, " +
        $"candidate={refusal.CandidateDesign is not null}, diagnostics={string.Join(" | ", refusal.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}");
}
Console.WriteLine("DiagnosticOnly conditional-return CFG PASS; MissingElse oracle=50; Nested oracle=64; " +
    "ContinueAfterIf/SideEffectBranch refusals=passed; source maps and HWIR validation=passed.");
byte[] switchSource = Encoding.UTF8.GetBytes(
    "namespace HlsSwitchSmoke { public static class Logic { " +
    "public static uint Select(uint code, uint a, uint b) => code switch { 1u => a, _ => b }; " +
    "public static uint SelectThreeWay(uint code, uint a, uint b, uint fallback) => code switch { 1u => a, 2u => b, _ => fallback }; " +
    "public static uint SelectFourWay(uint code, uint a, uint b, uint c, uint fallback) => code switch { 1u => a, 2u => b, 3u => c, _ => fallback }; " +
    "public static uint SelectFiveWay(uint code, uint a, uint b, uint c, uint d, uint fallback) => code switch { 1u => a, 2u => b, 3u => c, 4u => d, _ => fallback }; " +
    "public static uint SelectSixWay(uint code, uint a, uint b, uint c, uint d, uint e, uint fallback) => code switch { 1u => a, 2u => b, 3u => c, 4u => d, 5u => e, _ => fallback }; " +
    "public static sbyte SelectSigned(sbyte code, sbyte a, sbyte b, sbyte c, sbyte fallback) => code switch { -1 => a, 0 => b, 1 => c, _ => fallback }; " +
    "public static sbyte SelectFiveWaySigned(sbyte code, sbyte a, sbyte b, sbyte c, sbyte d, sbyte fallback) => code switch { -128 => a, -1 => b, 0 => c, 127 => d, _ => fallback }; " +
    "public static uint Relational(uint code, uint a, uint b) => code switch { >= 1u => a, _ => b }; " +
    "public static uint Guarded(uint code, uint a, uint b) => code switch { 1u when a < b => a, _ => b }; " +
    "public static uint ThreeWayGuarded(uint code, uint a, uint b, uint c, uint fallback) => code switch { 1u => a, 2u => b, 3u when c != 0u => c, _ => fallback }; " +
    "} }");
string switchText = Encoding.UTF8.GetString(switchSource);
var switchInputs = new PinnedRoslynCandidateInputs("switch.cs", "HlsSwitchSmoke",
    [("switch.cs", switchSource, Sha(switchSource))], metadataRows);
string switchDigest = switchInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionRootV1 SwitchBinding(string member, string[]? parameterTypes = null,
    string returnType = "System.UInt32", int width = 32, string signedness = "unsigned") => new("hls-switch-" + member.ToLowerInvariant(),
    "HlsSwitchSmoke", "switch.cs", Sha(switchSource),
    switchText.IndexOf("public static " + (returnType == "System.SByte" ? "sbyte " : "uint ") + member, StringComparison.Ordinal),
    switchText.IndexOf(';', switchText.IndexOf("public static " + (returnType == "System.SByte" ? "sbyte " : "uint ") + member, StringComparison.Ordinal)) -
        switchText.IndexOf("public static " + (returnType == "System.SByte" ? "sbyte " : "uint ") + member, StringComparison.Ordinal) + 1,
    "HlsSwitchSmoke.Logic", member, "method", 0,
    parameterTypes ?? ["System.UInt32", "System.UInt32", "System.UInt32"], returnType,
    "hls_switch_" + member.ToLowerInvariant(), "hls-switch-" + member.ToLowerInvariant(),
    width, signedness, "wrap", 0, 1);
var switchCompanion = new CSharpHlsCompanionSetV1(CSharpHlsCompanionSchemas.V1,
    CSharpHlsCompanionSchemas.ScalarProfileV1, switchDigest,
    [SwitchBinding("Select"), SwitchBinding("SelectThreeWay",
         ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"]),
     SwitchBinding("SelectFourWay", ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"]),
     SwitchBinding("SelectFiveWay", ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"]),
     SwitchBinding("SelectSixWay", ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"]),
     SwitchBinding("SelectSigned", ["System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.SByte"],
         "System.SByte", 8, "signed"),
     SwitchBinding("SelectFiveWaySigned", ["System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.SByte", "System.SByte"],
         "System.SByte", 8, "signed"),
     SwitchBinding("Relational"), SwitchBinding("Guarded"), SwitchBinding("ThreeWayGuarded",
         ["System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32", "System.UInt32"])]);
byte[] switchCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(switchCompanion);
var switchResolution = CSharpHlsCompanionResolverV1.Resolve(switchCompanionBytes, switchDigest,
    "https://example.invalid/cw-hls-switch-smoke", "0123456789abcdef0123456789abcdef01234567",
    switchInputs, hlsToolchain);
HardwareBindingEntry switchBinding = switchResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-switch-select");
var switchFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.Select(System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
    switchBinding);
HwNode[] switchNodes = switchFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode? switchEquality = switchNodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Opcode == "eq");
HwOperationNode? switchMux = switchNodes.OfType<HwOperationNode>().SingleOrDefault(node => node.Opcode == "mux");
HwConstantNode? switchConstant = switchNodes.OfType<HwConstantNode>().SingleOrDefault();
Check(switchResolution.Status == "Resolved" && switchFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      switchEquality is { Operands.Count: 2 } && switchEquality.Operands[0] == "code" &&
      switchMux is { Operands.Count: 3 } && switchMux.Operands[0] == switchEquality.Id &&
      switchMux.Operands[1] == "a" && switchMux.Operands[2] == "b" &&
      switchEquality.Operands[1] == switchConstant?.Id && switchConstant?.BitPattern ==
          "00000000000000000000000000000001",
    "one exact uint switch constant followed by discard must prove CFG and lower as equality plus source-ordered mux");
HardwareBindingEntry threeWayBinding = switchResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-switch-selectthreeway");
var threeWayFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.SelectThreeWay(System.UInt32,System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
    threeWayBinding);
HwOperationNode[] threeWayNodes = threeWayFrontend.CandidateDesign?.Modules.Single().Nodes.OfType<HwOperationNode>().ToArray() ?? [];
HwOperationNode[] threeWayMuxes = threeWayNodes.Where(node => node.Opcode == "mux").ToArray();
HwOperationNode[] threeWayEqualities = threeWayNodes.Where(node => node.Opcode == "eq").ToArray();
Check(threeWayFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      threeWayEqualities.Length == 2 && threeWayMuxes.Length == 2 &&
      threeWayMuxes.Any(node => node.Operands.Count == 3 && node.Operands[1] == "b" && node.Operands[2] == "fallback") &&
      threeWayMuxes.Any(node => node.Operands.Count == 3 && node.Operands[1] == "a" &&
          threeWayMuxes.Any(inner => inner.Id == node.Operands[2] && inner.Operands[1] == "b" &&
              inner.Operands[2] == "fallback")),
    "two distinct exact integral constants followed by discard must prove ordered CFG fallback and nested mux lowering");
HardwareBindingEntry fourWayBinding = switchResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-switch-selectfourway");
var fourWayFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.SelectFourWay(System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
    fourWayBinding);
HwNode[] fourWayNodes = fourWayFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode[] fourWayMuxes = fourWayNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
HwOperationNode[] fourWayEqualities = fourWayNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "eq").ToArray();
Dictionary<string, string?> fourWayConstantPatterns = fourWayEqualities.ToDictionary(
    equality => equality.Id,
    equality => fourWayNodes.OfType<HwConstantNode>().SingleOrDefault(constant => constant.Id == equality.Operands[1])?.BitPattern,
    StringComparer.Ordinal);
HwOperationNode? selectC = fourWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "c" && node.Operands[2] == "fallback");
HwOperationNode? selectB = fourWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "b" && node.Operands[2] == selectC?.Id);
HwOperationNode? selectA = fourWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "a" && node.Operands[2] == selectB?.Id);
Check(fourWayFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      fourWayEqualities.Length == 3 && fourWayMuxes.Length == 3 &&
      fourWayEqualities.All(node => node.Operands.Count == 2 && node.Operands[0] == "code") &&
      fourWayConstantPatterns.Values.Order(StringComparer.Ordinal).SequenceEqual(new[] {
          "00000000000000000000000000000001", "00000000000000000000000000000010",
          "00000000000000000000000000000011" }.Order(StringComparer.Ordinal), StringComparer.Ordinal) &&
      selectC is not null && selectB is not null && selectA is not null &&
      selectC.Operands[0] == fourWayEqualities.Single(node => fourWayConstantPatterns[node.Id] ==
          "00000000000000000000000000000011").Id &&
      selectB.Operands[0] == fourWayEqualities.Single(node => fourWayConstantPatterns[node.Id] ==
          "00000000000000000000000000000010").Id &&
      selectA.Operands[0] == fourWayEqualities.Single(node => fourWayConstantPatterns[node.Id] ==
          "00000000000000000000000000000001").Id,
    "three distinct exact uint switch constants followed by discard must prove the 12-block CFG and lower to a source-ordered equality/mux chain");
HardwareBindingEntry fiveWayBinding = switchResolution.Bindings.Single(binding => binding.BindingId == "hls-switch-selectfiveway");
var fiveWayFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.SelectFiveWay(System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
    fiveWayBinding);
HwNode[] fiveWayNodes = fiveWayFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode[] fiveWayMuxes = fiveWayNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
HwOperationNode[] fiveWayEqualities = fiveWayNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "eq").ToArray();
Dictionary<string, HwConstantNode?> fiveWayConstants = fiveWayEqualities.ToDictionary(
    equality => equality.Id,
    equality => fiveWayNodes.OfType<HwConstantNode>().SingleOrDefault(constant => constant.Id == equality.Operands[1]),
    StringComparer.Ordinal);
string[] fiveWayExpectedPatterns = [
    "00000000000000000000000000000001", "00000000000000000000000000000010",
    "00000000000000000000000000000011", "00000000000000000000000000000100"];
HwOperationNode? fiveWayFallback = fiveWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "d" && node.Operands[2] == "fallback");
HwOperationNode? fiveWayC = fiveWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "c" && node.Operands[2] == fiveWayFallback?.Id);
HwOperationNode? fiveWayB = fiveWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "b" && node.Operands[2] == fiveWayC?.Id);
HwOperationNode? fiveWayA = fiveWayMuxes.SingleOrDefault(node => node.Operands.Count == 3 &&
    node.Operands[1] == "a" && node.Operands[2] == fiveWayB?.Id);
Check(fiveWayFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      fiveWayEqualities.Length == 4 && fiveWayMuxes.Length == 4 &&
      fiveWayEqualities.All(node => node.Operands.Count == 2 && node.Operands[0] == "code") &&
      fiveWayConstants.Values.All(constant => constant is { Type.Width: 32, Type.Signedness: HwSignedness.Unsigned }) &&
      fiveWayConstants.Values.Select(constant => constant!.BitPattern).Order(StringComparer.Ordinal)
          .SequenceEqual(fiveWayExpectedPatterns.Order(StringComparer.Ordinal), StringComparer.Ordinal) &&
      fiveWayMuxes.All(node => node.ResultType.Width == 32 && node.ResultType.Signedness == HwSignedness.Unsigned) &&
      fiveWayFallback is not null && fiveWayC is not null && fiveWayB is not null && fiveWayA is not null &&
      fiveWayEqualities.Single(node => fiveWayConstants[node.Id]!.BitPattern == fiveWayExpectedPatterns[3]).Id == fiveWayFallback.Operands[0] &&
      fiveWayEqualities.Single(node => fiveWayConstants[node.Id]!.BitPattern == fiveWayExpectedPatterns[2]).Id == fiveWayC.Operands[0] &&
      fiveWayEqualities.Single(node => fiveWayConstants[node.Id]!.BitPattern == fiveWayExpectedPatterns[1]).Id == fiveWayB.Operands[0] &&
      fiveWayEqualities.Single(node => fiveWayConstants[node.Id]!.BitPattern == fiveWayExpectedPatterns[0]).Id == fiveWayA.Operands[0],
    $"four distinct exact uint constants plus final discard must admit all five selector outcomes as four source-ordered eq/mux stages with unsigned 32-bit values: verdict={fiveWayFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", fiveWayFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}, eq={fiveWayEqualities.Length}, mux={fiveWayMuxes.Length}");
HardwareBindingEntry signedBinding = switchResolution.Bindings.Single(binding =>
    binding.BindingId == "hls-switch-selectsigned");
var signedFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.SelectSigned(System.SByte,System.SByte,System.SByte,System.SByte,System.SByte):System.SByte"),
    signedBinding);
HwNode[] signedNodes = signedFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode[] signedMuxes = signedNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
HwOperationNode[] signedEqualities = signedNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "eq").ToArray();
Dictionary<string, HwNode> signedNodesById = signedNodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
ulong ConstantBits(string id, IReadOnlyDictionary<string, HwNode> nodesById)
{
    HwNode node = nodesById[id];
    if (node is HwConstantNode constant) return Convert.ToUInt64(constant.BitPattern, 2);
    if (node is not HwOperationNode operation || operation.Opcode is not ("trunc" or "bitcast" or "sub"))
        throw new InvalidOperationException("Signed switch constant has an unsupported HWIR expression: " + id);
    ulong mask = operation.ResultType.Width == 64 ? ulong.MaxValue : (1UL << operation.ResultType.Width) - 1;
    ulong left = ConstantBits(operation.Operands[0], nodesById);
    ulong value = operation.Opcode == "sub"
        ? unchecked(left - ConstantBits(operation.Operands[1], nodesById))
        : left;
    return value & mask;
}
string[] signedConstantPatterns = signedEqualities.Select(equality =>
    Convert.ToString((long)ConstantBits(equality.Operands[1], signedNodesById), 2).PadLeft(8, '0')).ToArray();
Check(signedFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted && signedEqualities.Length == 3 &&
      signedMuxes.Length == 3 && signedMuxes.All(node => node.ResultType.Width == 8 && node.ResultType.Signedness == HwSignedness.Signed) &&
      signedEqualities.All(node => signedNodesById[node.Operands[1]] is HwOperationNode { ResultType.Width: 8, ResultType.Signedness: HwSignedness.Signed }) &&
      signedConstantPatterns.Order(StringComparer.Ordinal).SequenceEqual(new[] { "00000000", "00000001", "11111111" },
          StringComparer.Ordinal),
    $"three signed sbyte switch constants must retain 8-bit two's-complement equality patterns and signed mux results: verdict={signedFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", signedFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}, eq={signedEqualities.Length}, mux={signedMuxes.Length}, patterns={string.Join(",", signedConstantPatterns)}");
HardwareBindingEntry fiveWaySignedBinding = switchResolution.Bindings.Single(binding => binding.BindingId == "hls-switch-selectfivewaysigned");
var fiveWaySignedFrontend = new BoundedRoslynHardwareFrontend(switchInputs).Extract(switchInputs.CreateRequest(
    hlsToolchain, "HlsSwitchSmoke.Logic.SelectFiveWaySigned(System.SByte,System.SByte,System.SByte,System.SByte,System.SByte,System.SByte):System.SByte"),
    fiveWaySignedBinding);
HwNode[] fiveWaySignedNodes = fiveWaySignedFrontend.CandidateDesign?.Modules.Single().Nodes.ToArray() ?? [];
HwOperationNode[] fiveWaySignedMuxes = fiveWaySignedNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "mux").ToArray();
HwOperationNode[] fiveWaySignedEqualities = fiveWaySignedNodes.OfType<HwOperationNode>().Where(node => node.Opcode == "eq").ToArray();
Dictionary<string, HwNode> fiveWaySignedNodesById = fiveWaySignedNodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
string[] fiveWaySignedPatterns = fiveWaySignedEqualities.Select(equality =>
    Convert.ToString((long)ConstantBits(equality.Operands[1], fiveWaySignedNodesById), 2).PadLeft(8, '0')).ToArray();
Check(fiveWaySignedFrontend.Admission.Verdict == HwAdmissionVerdict.Admitted &&
      fiveWaySignedEqualities.Length == 4 && fiveWaySignedMuxes.Length == 4 &&
      fiveWaySignedMuxes.All(node => node.ResultType.Width == 8 && node.ResultType.Signedness == HwSignedness.Signed) &&
      fiveWaySignedEqualities.All(node => fiveWaySignedNodesById[node.Operands[1]] is HwOperationNode
          { ResultType.Width: 8, ResultType.Signedness: HwSignedness.Signed }) &&
      fiveWaySignedPatterns.Order(StringComparer.Ordinal).SequenceEqual(
          new[] { "10000000", "11111111", "00000000", "01111111" }.Order(StringComparer.Ordinal), StringComparer.Ordinal),
    $"four signed sbyte constants must retain 8-bit two's-complement patterns and signed mux results: verdict={fiveWaySignedFrontend.Admission.Verdict}, diagnostics={string.Join(" | ", fiveWaySignedFrontend.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message))}, eq={fiveWaySignedEqualities.Length}, mux={fiveWaySignedMuxes.Length}, patterns={string.Join(",", fiveWaySignedPatterns)}");
foreach ((string member, string selector) in new[]
         { ("SelectSixWay", "HlsSwitchSmoke.Logic.SelectSixWay(System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
           ("Relational", "HlsSwitchSmoke.Logic.Relational(System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
           ("Guarded", "HlsSwitchSmoke.Logic.Guarded(System.UInt32,System.UInt32,System.UInt32):System.UInt32"),
           ("ThreeWayGuarded", "HlsSwitchSmoke.Logic.ThreeWayGuarded(System.UInt32,System.UInt32,System.UInt32,System.UInt32,System.UInt32):System.UInt32") })
{
    HardwareBindingEntry refusalBinding = switchResolution.Bindings.Single(binding =>
        binding.BindingId == "hls-switch-" + member.ToLowerInvariant());
    var refusal = new BoundedRoslynHardwareFrontend(switchInputs).Extract(
        switchInputs.CreateRequest(hlsToolchain, selector), refusalBinding);
    Check(refusal.Admission.Verdict == HwAdmissionVerdict.Refused && refusal.CandidateDesign is null,
        "switch expressions with relational patterns or guards must remain refused: " + member);
}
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
if (Directory.Exists(referencePack10))
{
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
    Snapshot = secondProjectCapture.Snapshot with
    {
        GeneratorInputs = null, NullableMode = null, ImplicitUsingsMode = null, LanguageVersion = null, OutputType = null
    },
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
}
else
{
    Console.WriteLine("EvidenceUnavailable CSharpHlsProjectCapture net10.0.15 reference pack is absent; second TFM capture/publication=NotRun.");
}
Directory.Delete(projectRoot, true);
string compilerProfileRoot = Path.Combine(Path.GetTempPath(), "cw-hls-compiler-profile-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(compilerProfileRoot);
await File.WriteAllBytesAsync(Path.Combine(compilerProfileRoot, "logic.cs"), positiveSource);
await File.WriteAllBytesAsync(Path.Combine(compilerProfileRoot, "helper.cs"), helperSource);
await File.WriteAllBytesAsync(Path.Combine(compilerProfileRoot, "other.cs"), nonHardwareSource);
Directory.CreateDirectory(Path.Combine(compilerProfileRoot, "lib"));
await File.WriteAllBytesAsync(Path.Combine(compilerProfileRoot, "lib", "CircuitWeave.Contracts.dll"),
    await File.ReadAllBytesAsync(typeof(HwClockedAttribute).Assembly.Location));
await File.WriteAllTextAsync(Path.Combine(compilerProfileRoot, "profile.cs"),
    "namespace HlsSmoke; public static class ProfileSemantics { public static Guid Empty => Guid.Empty; public static string? Echo(string? value) => value; }");
string compilerProfileProjectPath = Path.Combine(compilerProfileRoot, "HlsSmokeProfile.csproj");
await File.WriteAllTextAsync(compilerProfileProjectPath, """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net11.0</TargetFramework><LangVersion>15.0</LangVersion>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems><ImplicitUsings>enable</ImplicitUsings>
        <Nullable>enable</Nullable><OutputType>Library</OutputType>
        <GenerateAssemblyInfo>false</GenerateAssemblyInfo><GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>
        <AllowUnsafeBlocks>false</AllowUnsafeBlocks><AssemblyName>HlsSmoke</AssemblyName><DefineConstants>HLS_SMOKE</DefineConstants>
      </PropertyGroup>
      <ItemGroup>
        <Compile Include="logic.cs" /><Compile Include="helper.cs" /><Compile Include="other.cs" /><Compile Include="profile.cs" />
        <Reference Include="CircuitWeave.Contracts"><HintPath>lib/CircuitWeave.Contracts.dll</HintPath></Reference>
      </ItemGroup>
    </Project>
    """);
string compilerProfileCapturePath = Path.Combine(compilerProfileRoot, "capture.json");
int compilerProfileCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", compilerProfileProjectPath, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--output", compilerProfileCapturePath]);
Check(compilerProfileCaptureExit == 0 && File.Exists(compilerProfileCapturePath),
    "SDK capture must preserve an explicitly enabled nullable and implicit-using compiler profile");
string unpinnedRoslynComponentProject = Path.Combine(compilerProfileRoot, "UnpinnedRoslynComponent.csproj");
string unpinnedRoslynComponentText = (await File.ReadAllTextAsync(compilerProfileProjectPath)).Replace(
    "</PropertyGroup>", "<IsRoslynComponent>true</IsRoslynComponent></PropertyGroup>", StringComparison.Ordinal);
await File.WriteAllTextAsync(unpinnedRoslynComponentProject, unpinnedRoslynComponentText);
string unpinnedRoslynComponentCapture = Path.Combine(compilerProfileRoot, "unpinned-roslyn-component.json");
int unpinnedRoslynComponentExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", unpinnedRoslynComponentProject, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--output", unpinnedRoslynComponentCapture]);
Check(unpinnedRoslynComponentExit == 2 && !File.Exists(unpinnedRoslynComponentCapture),
    "capture must refuse IsRoslynComponent outside its exact project-SHA profile");
string unpinnedPrivateAssetsProject = Path.Combine(compilerProfileRoot, "UnpinnedPrivateAssets.csproj");
string unpinnedPrivateAssetsText = (await File.ReadAllTextAsync(compilerProfileProjectPath)).Replace(
    "</Project>", "<ItemGroup><PackageReference Include=\"Microsoft.CodeAnalysis.CSharp\" Version=\"5.12.0\" PrivateAssets=\"all\" /></ItemGroup></Project>",
    StringComparison.Ordinal);
await File.WriteAllTextAsync(unpinnedPrivateAssetsProject, unpinnedPrivateAssetsText);
string unpinnedPrivateAssetsCapture = Path.Combine(compilerProfileRoot, "unpinned-private-assets.json");
int unpinnedPrivateAssetsExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", unpinnedPrivateAssetsProject, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--output", unpinnedPrivateAssetsCapture]);
Check(unpinnedPrivateAssetsExit == 2 && !File.Exists(unpinnedPrivateAssetsCapture),
    "capture must refuse PrivateAssets metadata outside its exact project-SHA profile");
string capabilityProbeSource = Path.Combine(compilerProfileRoot, "CapabilityProbe.cs");
await File.WriteAllTextAsync(capabilityProbeSource, "namespace HlsSmoke; public sealed class CapabilityProbe { }");
string capabilityProbeProject = Path.Combine(compilerProfileRoot, "CapabilityProbe.csproj");
await File.WriteAllTextAsync(capabilityProbeProject, """
    <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
      <TargetFramework>net11.0</TargetFramework><Configuration>Debug</Configuration>
      <AssemblyName>CapabilityProbe</AssemblyName><LangVersion>15.0</LangVersion>
      <EnableDefaultCompileItems>true</EnableDefaultCompileItems><ImplicitUsings></ImplicitUsings>
      <Nullable></Nullable><OutputType>Library</OutputType><GenerateAssemblyInfo>true</GenerateAssemblyInfo>
      <GenerateTargetFrameworkAttribute>true</GenerateTargetFrameworkAttribute><AllowUnsafeBlocks>false</AllowUnsafeBlocks>
      <CheckForOverflowUnderflow>false</CheckForOverflowUnderflow><IsRoslynComponent>true</IsRoslynComponent>
    </PropertyGroup></Project>
    """);
Type evaluatorType = typeof(CSharpHlsProjectCaptureV1).Assembly.GetType("CircuitWeave.Cli.CSharpHlsMsBuildEvaluatorV1", throwOnError: true)!;
MethodInfo evaluateMethod = evaluatorType.GetMethod("Evaluate", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
Dictionary<string, string> capabilityExpectedProperties = new(StringComparer.Ordinal)
{
    ["TargetFramework"] = "net11.0", ["Configuration"] = "Debug", ["AssemblyName"] = "CapabilityProbe",
    ["LangVersion"] = "15.0", ["EnableDefaultCompileItems"] = "true", ["ImplicitUsings"] = "",
    ["Nullable"] = "", ["OutputType"] = "Library", ["GenerateAssemblyInfo"] = "true",
    ["GenerateTargetFrameworkAttribute"] = "true", ["AllowUnsafeBlocks"] = "false",
    ["CheckForOverflowUnderflow"] = "false", ["IsRoslynComponent"] = "true"
};
object? capabilityEvaluation = evaluateMethod.Invoke(null, [capabilityProbeProject, "net11.0", "Debug",
    CSharpHlsRequestReaderV2.BuildSdkVersion, null, null, null, null, null, capabilityExpectedProperties,
    dotnetRoot, false, false, true, false, null, false, null, null, null, false]);
Check(capabilityEvaluation is not null,
    "pinned SDK evaluator must validate the RoslynComponent ProjectCapability for the exact component profile");
CSharpHlsProjectCaptureResultV1 compilerProfileCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(compilerProfileCapturePath), captureReadOptions)!;
CSharpHlsSnapshotV1 compilerProfileSnapshot = compilerProfileCapture.Snapshot;
string csharp13ProjectPath = Path.Combine(compilerProfileRoot, "CSharp13.csproj");
await File.WriteAllTextAsync(csharp13ProjectPath, (await File.ReadAllTextAsync(compilerProfileProjectPath))
    .Replace("<LangVersion>15.0</LangVersion>", "<LangVersion>13.0</LangVersion>", StringComparison.Ordinal));
string csharp13CapturePath = Path.Combine(compilerProfileRoot, "csharp13-capture.json");
int csharp13CaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", csharp13ProjectPath, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--output", csharp13CapturePath]);
Check(csharp13CaptureExit == 0 && File.Exists(csharp13CapturePath),
    "capture must admit evaluated LangVersion 13.0 and emit capture v6");
CSharpHlsProjectCaptureResultV1 csharp13Capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(csharp13CapturePath), captureReadOptions)!;
Check(csharp13Capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType &&
      csharp13Capture.Snapshot.LanguageVersion == "13.0" && csharp13Capture.Snapshot.OutputType == "Library",
    "capture v7 must carry effective root LangVersion 13.0 and Library output type");
string omittedLangVersionProjectPath = Path.Combine(compilerProfileRoot, "OmittedLangVersion.csproj");
await File.WriteAllTextAsync(omittedLangVersionProjectPath, (await File.ReadAllTextAsync(compilerProfileProjectPath))
    .Replace("<LangVersion>15.0</LangVersion>", "", StringComparison.Ordinal));
string omittedLangVersionCapturePath = Path.Combine(compilerProfileRoot, "omitted-langversion-capture.json");
int omittedLangVersionCaptureExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", omittedLangVersionProjectPath, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--graph-root", compilerProfileRoot,
    "--output", omittedLangVersionCapturePath]);
Check(omittedLangVersionCaptureExit == 0 && File.Exists(omittedLangVersionCapturePath),
    "capture v6 must evaluate omitted LangVersion in a graph-root capture");
CSharpHlsProjectCaptureResultV1 omittedLangVersionCapture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(
    await File.ReadAllBytesAsync(omittedLangVersionCapturePath), captureReadOptions)!;
Check(omittedLangVersionCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType &&
      omittedLangVersionCapture.Snapshot.LanguageVersion == "15.0" &&
      omittedLangVersionCapture.Snapshot.OutputType == "Library",
    "capture v7 must normalize omitted LangVersion to 15.0 and bind Library output type");
CSharpHlsSnapshotFileV1 globalUsingsSource = compilerProfileSnapshot.Sources.Single(source =>
    source.Path.StartsWith("sdk-generated/", StringComparison.Ordinal) && source.Path.EndsWith("GlobalUsings.g.cs", StringComparison.Ordinal));
Check(compilerProfileCapture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType &&
      compilerProfileSnapshot.NullableMode == "enable" && compilerProfileSnapshot.ImplicitUsingsMode == "enable" &&
      compilerProfileSnapshot.LanguageVersion == "15.0" && compilerProfileSnapshot.OutputType == "Library" &&
      Encoding.UTF8.GetString(Convert.FromBase64String(globalUsingsSource.Base64)).Contains("global using", StringComparison.Ordinal),
    "capture v7 must carry compiler modes, language/output types and exact generated global-using source bytes");
// Isolate compiler-profile identity from generator execution. The real capture includes SDK analyzer inputs;
// request-from-capture must preserve CWHLS1017 until those generators have outputs or a host observation.
CSharpHlsSnapshotV1 compilerProfileRequestSnapshot = compilerProfileSnapshot with
{ GeneratorInputs = null, GeneratedSources = null, GeneratorObservation = null, GeneratorAttestation = null,
    LanguageVersion = null, OutputType = null };
PinnedRoslynCandidateInputs compilerProfileInputs = new(compilerProfileRequestSnapshot.PrimarySourcePath,
    compilerProfileRequestSnapshot.AssemblyName,
    compilerProfileRequestSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    compilerProfileRequestSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    compilerProfileRequestSnapshot.Defines, "Debug", compilerProfileRequestSnapshot.TargetFramework,
    compilerProfileRequestSnapshot.ProjectSha256, compilerProfileRequestSnapshot.Coverage, compilerProfileRequestSnapshot.CompileItemMode,
    nullableMode: compilerProfileRequestSnapshot.NullableMode!, implicitUsingsMode: compilerProfileRequestSnapshot.ImplicitUsingsMode!);
string compilerProfileDigest = compilerProfileInputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionSetV1 compilerProfileCompanions = multiRootCompanionSet with
{ SnapshotSha256 = compilerProfileDigest };
byte[] compilerProfileCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(compilerProfileCompanions);
byte[] compilerProfileCaptureBytes = await File.ReadAllBytesAsync(compilerProfileCapturePath);
CSharpHlsSemanticRequestContextV1 compilerProfileContext = semanticFactoryContext with
{ CompanionSha256 = Sha(compilerProfileCompanionBytes), CompanionBytes = compilerProfileCompanionBytes };
CSharpHlsSemanticRequestFactoryResultV1 unobservedCompilerProfileRequest = CSharpHlsSemanticRequestFactoryV1.Create(
    compilerProfileCaptureBytes, Sha(compilerProfileCaptureBytes), compilerProfileContext);
Check(unobservedCompilerProfileRequest.Status == "Refused" && unobservedCompilerProfileRequest.Code == "CWHLS1017",
    "profile capture with unobserved SDK source generators must keep the CWHLS1017 refusal");
CSharpHlsRequestV2 compilerProfileRequest = positiveRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithCompilerProfile,
    Snapshot = compilerProfileRequestSnapshot with { SourceRoot = @"C:\cw-hls\fixture" },
    CaptureSha256 = Sha(compilerProfileCaptureBytes),
    Companion = new(Sha(compilerProfileCompanionBytes), Convert.ToBase64String(compilerProfileCompanionBytes))
};
byte[] compilerProfileRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(compilerProfileRequest);
CSharpHlsRequestResultV2 compilerProfileRequestRead = CSharpHlsRequestReaderV2.Read(
    compilerProfileRequestBytes, Sha(compilerProfileRequestBytes));
Check(compilerProfileRequestRead.Status == "Ready" && compilerProfileRequestRead.Request is not null,
    $"request v11 must validate the typed compiler profile: {compilerProfileRequestRead.Code} {compilerProfileRequestRead.Message}");
PinnedRoslynProjectGraphCompilationV1 compilerProfileCompilation = compilerProfileRequestRead.Inputs!.CompileProjectGraph();
Microsoft.CodeAnalysis.ITypeSymbol profileSemantics = compilerProfileCompilation.Root.GetTypeByMetadataName("HlsSmoke.ProfileSemantics")!;
Microsoft.CodeAnalysis.IMethodSymbol nullableEcho = profileSemantics.GetMembers("Echo").OfType<Microsoft.CodeAnalysis.IMethodSymbol>().Single();
Microsoft.CodeAnalysis.IPropertySymbol implicitGuid = profileSemantics.GetMembers("Empty").OfType<Microsoft.CodeAnalysis.IPropertySymbol>().Single();
Check(compilerProfileRequestRead.Request!.SchemaVersion == CSharpHlsRequestReaderV2.SchemaWithCompilerProfile &&
      !compilerProfileCompilation.Root.GetDiagnostics().Any(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error) &&
      nullableEcho.ReturnType.NullableAnnotation == Microsoft.CodeAnalysis.NullableAnnotation.Annotated &&
      implicitGuid.Type.Name == "Guid" && implicitGuid.Type.ContainingNamespace.ToDisplayString() == "System",
    "request v11 must compile with nullable annotations and exact SDK-generated implicit global usings");
CSharpHlsRequestV2 compilerProfileValidatedRequest = compilerProfileRequestRead.Request!;
byte[] missingGlobalUsingsRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(
    compilerProfileValidatedRequest with { Snapshot = compilerProfileValidatedRequest.Snapshot with
    {
        Sources = compilerProfileValidatedRequest.Snapshot.Sources
            .Where(source => !source.Path.EndsWith("GlobalUsings.g.cs", StringComparison.Ordinal)).ToArray()
    } });
CSharpHlsRequestResultV2 missingGlobalUsingsRequest = CSharpHlsRequestReaderV2.Read(
    missingGlobalUsingsRequestBytes, Sha(missingGlobalUsingsRequestBytes));
Check(missingGlobalUsingsRequest.Status == "Refused" && missingGlobalUsingsRequest.Code == "CWHLS1021",
    "ImplicitUsings=enable must be refused without exact captured SDK GlobalUsings.g.cs bytes");
byte[] changedCompilerModeRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(
    compilerProfileValidatedRequest with { Snapshot = compilerProfileValidatedRequest.Snapshot with { NullableMode = "disable" } });
CSharpHlsRequestResultV2 changedCompilerModeRequest = CSharpHlsRequestReaderV2.Read(
    changedCompilerModeRequestBytes, Sha(changedCompilerModeRequestBytes));
Check(changedCompilerModeRequest.Status == "Refused" && changedCompilerModeRequest.Code == "CWHLS1010",
    "changing a typed compiler mode without rebinding the companion snapshot digest must be refused");
byte[] csharp13SourceBytes = Encoding.UTF8.GetBytes(
    "namespace HlsSmoke; public static class ProfileSemantics { public static int Count(params System.ReadOnlySpan<int> values) => values.Length; }");
CSharpHlsSnapshotV1 csharp13RequestSnapshot = compilerProfileRequestSnapshot with
{
    LanguageVersion = "13.0",
    GeneratedSources = [],
    Sources = compilerProfileRequestSnapshot.Sources.Select(source => source.Path == "profile.cs"
        ? new CSharpHlsSnapshotFileV1(source.Path, Sha(csharp13SourceBytes), Convert.ToBase64String(csharp13SourceBytes))
        : source).ToArray()
};
PinnedRoslynCandidateInputs csharp13Inputs = new(csharp13RequestSnapshot.PrimarySourcePath,
    csharp13RequestSnapshot.AssemblyName,
    csharp13RequestSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    csharp13RequestSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    csharp13RequestSnapshot.Defines, positiveRequest.Configuration, csharp13RequestSnapshot.TargetFramework,
    csharp13RequestSnapshot.ProjectSha256, csharp13RequestSnapshot.Coverage, csharp13RequestSnapshot.CompileItemMode,
    nullableMode: csharp13RequestSnapshot.NullableMode!, implicitUsingsMode: csharp13RequestSnapshot.ImplicitUsingsMode!,
    languageVersion: csharp13RequestSnapshot.LanguageVersion);
string csharp13Digest = csharp13Inputs.ComputeInputsDigest(hlsToolchain);
CSharpHlsCompanionSetV1 csharp13Companions = CSharpHlsCompanionSchemas.Parse(compilerProfileCompanionBytes) with
{ SnapshotSha256 = csharp13Digest };
byte[] csharp13CompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(csharp13Companions);
CSharpHlsRequestV2 csharp13Request = compilerProfileValidatedRequest with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectLanguageVersion,
    Snapshot = csharp13RequestSnapshot,
    Companion = new(Sha(csharp13CompanionBytes), Convert.ToBase64String(csharp13CompanionBytes))
};
byte[] csharp13RequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(csharp13Request);
CSharpHlsRequestResultV2 csharp13RequestRead = CSharpHlsRequestReaderV2.Read(csharp13RequestBytes, Sha(csharp13RequestBytes));
Check(csharp13RequestRead.Status == "Ready" && csharp13RequestRead.Inputs!.CompileProjectGraph().Root
          .GetDiagnostics().All(diagnostic => diagnostic.Severity != Microsoft.CodeAnalysis.DiagnosticSeverity.Error) &&
      csharp13RequestRead.Inputs.CompileProjectGraph().Root.GetTypeByMetadataName("HlsSmoke.ProfileSemantics")!
          .GetMembers("Count").OfType<Microsoft.CodeAnalysis.IMethodSymbol>().Single().Parameters[0].IsParams,
    "request v12 must bind C#13 collection params syntax using Roslyn CSharp13 parse options");
byte[] staleLanguageVersionRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(csharp13Request with
{
    Snapshot = csharp13Request.Snapshot with { LanguageVersion = "15.0" }
});
CSharpHlsRequestResultV2 staleLanguageVersionRequest = CSharpHlsRequestReaderV2.Read(
    staleLanguageVersionRequestBytes, Sha(staleLanguageVersionRequestBytes));
Check(staleLanguageVersionRequest.Status == "Refused" && staleLanguageVersionRequest.Code == "CWHLS1010",
    "changing a request v12 LangVersion without rebinding the companion digest must be refused");
byte[] csharp14FieldSourceBytes = Encoding.UTF8.GetBytes(
    "namespace HlsSmoke; public sealed class FieldFeature { public int Value { get => field; set => field = value; } }");
CSharpHlsSnapshotV1 csharp14FieldSnapshot = csharp13RequestSnapshot with
{
    Sources = csharp13RequestSnapshot.Sources.Select(source => source.Path == "profile.cs"
        ? new CSharpHlsSnapshotFileV1(source.Path, Sha(csharp14FieldSourceBytes), Convert.ToBase64String(csharp14FieldSourceBytes))
        : source).ToArray()
};
PinnedRoslynCandidateInputs csharp14FieldInputs = new(csharp14FieldSnapshot.PrimarySourcePath,
    csharp14FieldSnapshot.AssemblyName,
    csharp14FieldSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    csharp14FieldSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    csharp14FieldSnapshot.Defines, positiveRequest.Configuration, csharp14FieldSnapshot.TargetFramework,
    csharp14FieldSnapshot.ProjectSha256, csharp14FieldSnapshot.Coverage, csharp14FieldSnapshot.CompileItemMode,
    nullableMode: csharp14FieldSnapshot.NullableMode!, implicitUsingsMode: csharp14FieldSnapshot.ImplicitUsingsMode!,
    languageVersion: csharp14FieldSnapshot.LanguageVersion);
string csharp14FieldDigest = csharp14FieldInputs.ComputeInputsDigest(hlsToolchain);
byte[] csharp14FieldCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(csharp13Companions with
{ SnapshotSha256 = csharp14FieldDigest });
byte[] csharp14FieldRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(csharp13Request with
{
    Snapshot = csharp14FieldSnapshot,
    Companion = new(Sha(csharp14FieldCompanionBytes), Convert.ToBase64String(csharp14FieldCompanionBytes))
});
CSharpHlsRequestResultV2 csharp14FieldRead = CSharpHlsRequestReaderV2.Read(
    csharp14FieldRequestBytes, Sha(csharp14FieldRequestBytes));
bool csharp14FieldCompileRefused = false;
if (csharp14FieldRead.Status == "Ready")
{
    try { _ = csharp14FieldRead.Inputs!.CompileProjectGraph(); }
    catch (BoundedRoslynCandidateException) { csharp14FieldCompileRefused = true; }
}
Check(csharp14FieldRead.Status == "Ready" && csharp14FieldCompileRefused,
    "request v12 C#13 mode must reject the C#14-only field accessor feature at compile time");

// Request v13 binds the project's output kind independently from the host toolchain profile.
byte[] exeSourceBytes = Encoding.UTF8.GetBytes(
    "namespace HlsSmoke; public static class ExeEntry { public static int Main() => 0; }");
CSharpHlsSnapshotV1 exeSnapshot = csharp13RequestSnapshot with
{
    OutputType = "Exe",
    Sources = csharp13RequestSnapshot.Sources.Select(source => source.Path == "profile.cs"
        ? new CSharpHlsSnapshotFileV1(source.Path, Sha(exeSourceBytes), Convert.ToBase64String(exeSourceBytes))
        : source).ToArray()
};
PinnedRoslynCandidateInputs exeInputs = new(exeSnapshot.PrimarySourcePath, exeSnapshot.AssemblyName,
    exeSnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    exeSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    exeSnapshot.Defines, positiveRequest.Configuration, exeSnapshot.TargetFramework, exeSnapshot.ProjectSha256,
    exeSnapshot.Coverage, exeSnapshot.CompileItemMode, nullableMode: exeSnapshot.NullableMode!,
    implicitUsingsMode: exeSnapshot.ImplicitUsingsMode!, languageVersion: exeSnapshot.LanguageVersion,
    outputType: exeSnapshot.OutputType);
string exeDigest = exeInputs.ComputeInputsDigest(hlsToolchain);
byte[] exeCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(csharp13Companions with { SnapshotSha256 = exeDigest });
CSharpHlsRequestV2 exeRequest = csharp13Request with
{
    SchemaVersion = CSharpHlsRequestReaderV2.SchemaWithProjectOutputType,
    Snapshot = exeSnapshot,
    Companion = new(Sha(exeCompanionBytes), Convert.ToBase64String(exeCompanionBytes))
};
byte[] exeRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(exeRequest);
CSharpHlsRequestResultV2 exeRead = CSharpHlsRequestReaderV2.Read(exeRequestBytes, Sha(exeRequestBytes));
Check(exeRead.Status == "Ready" && exeRead.Inputs!.CompileProjectGraph().Root.Options.OutputKind ==
      Microsoft.CodeAnalysis.OutputKind.ConsoleApplication &&
      exeRead.Inputs.CompileProjectGraph().Root.GetEntryPoint(default) is not null,
    "request v13 Exe root must compile as a console application with its captured entry point");
byte[] staleOutputTypeBytes = CSharpHlsRequestReaderV2.SerializeCanonical(exeRequest with
{ Snapshot = exeRequest.Snapshot with { OutputType = "Library" } });
CSharpHlsRequestResultV2 staleOutputType = CSharpHlsRequestReaderV2.Read(staleOutputTypeBytes, Sha(staleOutputTypeBytes));
Check(staleOutputType.Status == "Refused" && staleOutputType.Code == "CWHLS1010",
    "changing request v13 outputType without rebinding the companion digest must be refused");
byte[] invalidOutputTypeBytes = CSharpHlsRequestReaderV2.SerializeCanonical(exeRequest with
{ Snapshot = exeRequest.Snapshot with { OutputType = "WinExe" } });
CSharpHlsRequestResultV2 invalidOutputType = CSharpHlsRequestReaderV2.Read(invalidOutputTypeBytes, Sha(invalidOutputTypeBytes));
Check(invalidOutputType.Status == "Refused" && invalidOutputType.Code == "CWHLS1023",
    "request v13 must refuse output types outside the Library/Exe contract");
byte[] noEntrySource = Encoding.UTF8.GetBytes("namespace HlsSmoke; public sealed class NoEntry { public int Value => 1; }");
CSharpHlsSnapshotV1 noEntrySnapshot = exeSnapshot with
{
    Sources = exeSnapshot.Sources.Select(source => source.Path == "profile.cs"
        ? new CSharpHlsSnapshotFileV1(source.Path, Sha(noEntrySource), Convert.ToBase64String(noEntrySource))
        : source).ToArray()
};
PinnedRoslynCandidateInputs noEntryInputs = new(noEntrySnapshot.PrimarySourcePath, noEntrySnapshot.AssemblyName,
    noEntrySnapshot.Sources.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    noEntrySnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    noEntrySnapshot.Defines, positiveRequest.Configuration, noEntrySnapshot.TargetFramework, noEntrySnapshot.ProjectSha256,
    noEntrySnapshot.Coverage, noEntrySnapshot.CompileItemMode, nullableMode: noEntrySnapshot.NullableMode!,
    implicitUsingsMode: noEntrySnapshot.ImplicitUsingsMode!, languageVersion: noEntrySnapshot.LanguageVersion,
    outputType: noEntrySnapshot.OutputType);
byte[] noEntryCompanionBytes = CSharpHlsCompanionSchemas.SerializeCanonical(csharp13Companions with
{ SnapshotSha256 = noEntryInputs.ComputeInputsDigest(hlsToolchain) });
byte[] noEntryRequestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(exeRequest with
{
    Snapshot = noEntrySnapshot,
    Companion = new(Sha(noEntryCompanionBytes), Convert.ToBase64String(noEntryCompanionBytes))
});
CSharpHlsRequestResultV2 noEntryRead = CSharpHlsRequestReaderV2.Read(noEntryRequestBytes, Sha(noEntryRequestBytes));
bool noEntryRefused = false;
try { _ = noEntryRead.Inputs!.CompileProjectGraph(); }
catch (BoundedRoslynCandidateException exception) { noEntryRefused = exception.Message.Contains("CS5001", StringComparison.Ordinal); }
Check(noEntryRead.Status == "Ready" && noEntryRefused,
    "request v13 Exe without Main must refuse with the Roslyn CS5001 entry-point diagnostic");

// An executable ProjectReference is emitted as an executable metadata image and remains referenceable.
byte[] exeChildSource = Encoding.UTF8.GetBytes("namespace ExeChild; public static class Entry { public static int Main() => 0; public static int Value() => 7; }");
var exeChild = new PinnedRoslynProjectNodeV1("ExeChild", "ExeChild",
    [new("entry.cs", exeChildSource, Sha(exeChildSource))],
    exeSnapshot.MetadataReferences.Select(file => new PinnedRoslynProjectFileV1(
        file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    defines: [], projectSha256: "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc",
    targetFramework: "net11.0", configuration: "Debug", compileItemMode: "SdkDefaults",
    nullableMode: exeSnapshot.NullableMode!, implicitUsingsMode: exeSnapshot.ImplicitUsingsMode!,
    languageVersion: "15.0", outputType: "Exe");
byte[] exeGraphSource = Encoding.UTF8.GetBytes("namespace ExeGraph; public static class Use { public static int Value => ExeChild.Entry.Value(); }");
var exeGraphRoot = new PinnedRoslynCandidateInputs("root.cs", "ExeGraphRoot",
    [("root.cs", exeGraphSource, Sha(exeGraphSource))],
    exeSnapshot.MetadataReferences.Select(file => (file.Path, Convert.FromBase64String(file.Base64), file.Sha256)).ToArray(),
    [], "Debug", exeSnapshot.TargetFramework, exeSnapshot.ProjectSha256, exeSnapshot.Coverage,
    exeSnapshot.CompileItemMode, nullableMode: exeSnapshot.NullableMode!, implicitUsingsMode: exeSnapshot.ImplicitUsingsMode!,
    languageVersion: "15.0", projectReferences: [exeChild]);
PinnedRoslynProjectGraphCompilationV1 exeGraphCompilation = exeGraphRoot.CompileProjectGraph();
RoslynProjectCompilationNode exeChildResult = exeGraphCompilation.Nodes.Single(node => node.ProjectId == "ExeChild");
Check(exeChildResult.Compilation.Options.OutputKind == Microsoft.CodeAnalysis.OutputKind.ConsoleApplication &&
      exeChildResult.Compilation.GetEntryPoint(default) is not null && exeChildResult.MetadataImage is { Length: > 0 } &&
      !exeGraphCompilation.Root.GetDiagnostics().Any(diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error),
    "Exe ProjectReference must emit a console metadata image usable by its referencing root");

string invalidNullableProject = File.ReadAllText(compilerProfileProjectPath).Replace(
    "<Nullable>enable</Nullable>", "<Nullable>unspecified</Nullable>", StringComparison.Ordinal);
string invalidNullableProjectPath = Path.Combine(compilerProfileRoot, "InvalidNullable.csproj");
await File.WriteAllTextAsync(invalidNullableProjectPath, invalidNullableProject);
string invalidNullableCapturePath = Path.Combine(compilerProfileRoot, "invalid-nullable-capture.json");
int invalidNullableExit = await CircuitWeave.Cli.Program.Main(["csharp-hls", "capture-project",
    "--project", invalidNullableProjectPath, "--tfm", "net11.0", "--configuration", "Debug",
    "--reference-pack", referencePack, "--dotnet-root", dotnetRoot, "--output", invalidNullableCapturePath]);
Check(invalidNullableExit == 2 && !File.Exists(invalidNullableCapturePath),
    "unsupported Nullable project values must retain a fail-closed capture refusal");
Directory.Delete(compilerProfileRoot, recursive: true);
Console.WriteLine("CW-INT-05 real DI + cancellation/refusal: Passed; pinned RTL: " +
    (OperatingSystem.IsLinux() && !string.IsNullOrWhiteSpace(firtoolPath)
        ? "NotRun (qualified isolated ToolBridge unavailable)" : "NotRun") + "; independent verifier: NotRun");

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

// Regression for the retained handoff's atomic receipt → manifest artifact SHA join.
// NotRun/Refused receipts must omit RTL pins; required core pins must resolve.
{
    JsonObject atomic = JsonNode.Parse("{\"sourceInventory\":{\"artifactId\":\"csharp-hls-source-inventory\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}}")!.AsObject();
    JsonArray manifest = JsonNode.Parse("[{\"id\":\"csharp-hls-source-inventory\",\"kind\":\"sourceInventory\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]")!.AsArray();
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(atomic, manifest, "sourceInventory", required: true);

    JsonArray mismatchedManifest = JsonNode.Parse("[{\"id\":\"csharp-hls-source-inventory\",\"kind\":\"sourceInventory\",\"sha256\":\"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\"}]")!.AsArray();
    bool mismatchRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(atomic, mismatchedManifest, "sourceInventory", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("SHA join failed", StringComparison.Ordinal)) { mismatchRefused = true; }
    Check(mismatchRefused, "atomic receipt/manifest SHA mismatch must be refused");

    JsonArray wrongKindManifest = JsonNode.Parse("[{\"id\":\"csharp-hls-source-inventory\",\"kind\":\"hardwareIr\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]")!.AsArray();
    bool wrongKindRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(atomic, wrongKindManifest, "sourceInventory", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("wrong kind", StringComparison.Ordinal)) { wrongKindRefused = true; }
    Check(wrongKindRefused, "atomic receipt must reject a same-SHA artifact with the wrong manifest kind");

    JsonArray wrongRoleManifest = JsonNode.Parse("[{\"id\":\"different-source-inventory\",\"kind\":\"sourceInventory\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]")!.AsArray();
    bool wrongRoleRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(atomic, wrongRoleManifest, "sourceInventory", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("does not resolve", StringComparison.Ordinal)) { wrongRoleRefused = true; }
    Check(wrongRoleRefused, "atomic receipt must reject a pin that does not resolve to its manifest role");

    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(new JsonObject(), new JsonArray(), "rtl", required: false);
    bool missingCorePinRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(new JsonObject(), new JsonArray(), "sourceInventory", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("artifact pin missing", StringComparison.Ordinal)) { missingCorePinRefused = true; }
    Check(missingCorePinRefused, "required atomic receipt pin must be refused when absent");
    Check(CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus("CandidateOnly") &&
        CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus("NotRun") &&
        CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus("Refused"),
        "atomic receipt must support all producer codec RTL status values");
    Check(!CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus("Accepted") &&
        !CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus("Candidate") &&
        !CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedAtomicRtlStatus(null),
        "atomic receipt must refuse unknown or absent RTL statuses");
    bool candidateMissingRtlRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        new JsonObject { ["rtlStatus"] = "CandidateOnly" }, new JsonArray(), "rtl", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("artifact pin missing", StringComparison.Ordinal)) { candidateMissingRtlRefused = true; }
    Check(candidateMissingRtlRefused, "CandidateOnly atomic receipt requires its RTL pin");
    JsonObject candidateRtl = new JsonObject
    {
        ["rtlStatus"] = "CandidateOnly",
        ["rtl"] = new JsonObject { ["artifactId"] = "rtl-000", ["sha256"] = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
    };
    bool candidateWithoutManifestRtlRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(candidateRtl, new JsonArray(), "rtl", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("does not resolve", StringComparison.Ordinal)) { candidateWithoutManifestRtlRefused = true; }
    Check(candidateWithoutManifestRtlRefused, "CandidateOnly RTL pin must resolve to a manifest artifact");
    JsonArray wrongRtlKindManifest = JsonNode.Parse("[{\"id\":\"rtl-000\",\"kind\":\"candidateRunProvenance\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}]")!.AsArray();
    bool wrongRtlKindRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(candidateRtl, wrongRtlKindManifest, "rtl", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("wrong kind", StringComparison.Ordinal)) { wrongRtlKindRefused = true; }
    Check(wrongRtlKindRefused, "CandidateOnly RTL must resolve to a systemVerilog artifact");
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        new JsonObject { ["rtlStatus"] = "NotRun" }, new JsonArray(), "rtl", required: false);
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        new JsonObject { ["rtlStatus"] = "Refused" }, new JsonArray(), "rtl", required: false);
    bool notRunMissingLocationMapRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        new JsonObject { ["rtlStatus"] = "NotRun" }, new JsonArray(), "rtlLocationMap", required: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("artifact pin missing", StringComparison.Ordinal)) { notRunMissingLocationMapRefused = true; }
    Check(notRunMissingLocationMapRefused, "NotRun atomic receipt still requires its RTL location map");
    bool nonCandidateRtlRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        new JsonObject { ["rtl"] = new JsonObject { ["artifactId"] = "rtl-000", ["sha256"] = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" } },
        new JsonArray(), "rtl", required: false); }
    catch (InvalidDataException ex) when (ex.Message.Contains("present without candidate RTL status", StringComparison.Ordinal)) { nonCandidateRtlRefused = true; }
    Check(nonCandidateRtlRefused, "NotRun/Refused atomic receipt must refuse an RTL artifact pin");

    const string rootId = "root-candidate-a";
    const string hwirArtifactId = "hwir-root-candidate-a";
    const string rtlArtifactId = "rtl-000";
    const string hwirSha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    const string rtlSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    const string relativeEmissionPath = "csharp-hls-backend-emission-evidence.json";
    byte[] EmissionBytes(string evidenceRootId, string evidenceHwirSha = hwirSha, string evidenceRtlSha = rtlSha) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsBackendEmissionEvidenceCodecV1.Schema,
            status = "CandidateOnly",
            rootId = evidenceRootId,
            contractVersion = "1.0.0",
            moduleName = "candidate_a",
            hwir = new { artifactId = hwirArtifactId, sha256 = evidenceHwirSha },
            scalarAdmissionSha256 = new string('c', 64),
            mlirSha256 = new string('d', 64),
            firtoolVersion = "1.160.0",
            firtoolSha256 = new string('e', 64),
            fileListPath = "candidate_a.f",
            fileListSha256 = new string('f', 64),
            versionAuditSha256 = new string('1', 64),
            exportAuditSha256 = new string('2', 64),
            loweringDigest = new string('3', 64),
            rtl = new { artifactId = rtlArtifactId, sha256 = evidenceRtlSha }
        });
    void ValidateEmissionFixture(byte[] evidenceBytes)
    {
        string evidenceSha = Sha(evidenceBytes);
        JsonObject candidateAtomic = new()
        {
            ["rtlStatus"] = "CandidateOnly",
            ["rootId"] = rootId,
            ["canonicalHwirSha256"] = hwirSha,
            ["hwir"] = new JsonObject { ["artifactId"] = hwirArtifactId, ["sha256"] = hwirSha },
            ["rtl"] = new JsonObject { ["artifactId"] = rtlArtifactId, ["sha256"] = rtlSha },
            ["backendEmission"] = new JsonObject
            {
                ["artifactId"] = "csharp-hls-backend-emission-evidence",
                ["sha256"] = evidenceSha
            }
        };
        JsonArray emissionManifest = new()
        {
            new JsonObject
            {
                ["id"] = "csharp-hls-backend-emission-evidence",
                ["kind"] = "candidateRunProvenance",
                ["relativePath"] = relativeEmissionPath,
                ["sha256"] = evidenceSha
            }
        };
        var publicationFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["publication/" + relativeEmissionPath] = evidenceBytes
        };
        var emissionValidator = new CSharpHlsRetainedHandoffValidatorV1.Validator(
            Path.Combine(Path.GetTempPath(), "cw-hls-backend-emission-fixture.json"));
        emissionValidator.ValidateBackendEmissionEvidence(candidateAtomic, emissionManifest, publicationFiles);
    }
    ValidateEmissionFixture(EmissionBytes(rootId));
    bool backendRootMismatchRefused = false;
    try { ValidateEmissionFixture(EmissionBytes("different-root")); }
    catch (InvalidDataException ex) when (ex.Message.Contains("root does not match", StringComparison.Ordinal)) { backendRootMismatchRefused = true; }
    Check(backendRootMismatchRefused,
        "retained backend-emission evidence must bind its root to the atomic receipt after manifest SHA is recomputed");
    bool backendHwirMismatchRefused = false;
    try { ValidateEmissionFixture(EmissionBytes(rootId, new string('4', 64))); }
    catch (InvalidDataException ex) when (ex.Message.Contains("HWIR pin does not match", StringComparison.Ordinal)) { backendHwirMismatchRefused = true; }
    Check(backendHwirMismatchRefused,
        "retained backend-emission evidence must bind canonical HWIR identity to the atomic receipt");
    bool backendRtlMismatchRefused = false;
    try { ValidateEmissionFixture(EmissionBytes(rootId, evidenceRtlSha: new string('5', 64))); }
    catch (InvalidDataException ex) when (ex.Message.Contains("RTL pin does not match", StringComparison.Ordinal)) { backendRtlMismatchRefused = true; }
    Check(backendRtlMismatchRefused,
        "retained backend-emission evidence must bind candidate RTL identity to the atomic receipt");

    JsonObject matchingHandoff = JsonNode.Parse("{\"rtlStatus\":\"CandidateOnly\",\"rtlMapping\":\"Unmapped\"}")!.AsObject();
    JsonObject matchingAtomic = JsonNode.Parse("{\"rtlStatus\":\"CandidateOnly\",\"rtlMapping\":\"Unmapped\"}")!.AsObject();
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateHandoffAtomicRtlState(matchingHandoff, matchingAtomic);
    JsonObject statusMismatchHandoff = JsonNode.Parse("{\"rtlStatus\":\"NotRun\",\"rtlMapping\":\"Unmapped\"}")!.AsObject();
    bool statusMismatchRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateHandoffAtomicRtlState(statusMismatchHandoff, matchingAtomic); }
    catch (InvalidDataException ex) when (ex.Message.Contains("differs from the atomic receipt", StringComparison.Ordinal)) { statusMismatchRefused = true; }
    Check(statusMismatchRefused, "v3 handoff RTL status must match the atomic receipt");
    JsonObject mappingMismatchHandoff = JsonNode.Parse("{\"rtlStatus\":\"CandidateOnly\",\"rtlMapping\":\"Mapped\"}")!.AsObject();
    bool mappingMismatchRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateHandoffAtomicRtlState(mappingMismatchHandoff, matchingAtomic); }
    catch (InvalidDataException ex) when (ex.Message.Contains("differs from the atomic receipt", StringComparison.Ordinal)) { mappingMismatchRefused = true; }
    Check(mappingMismatchRefused, "v3 handoff RTL mapping must match the atomic receipt");
    Console.WriteLine("CW-INT-05 retained handoff atomic manifest pins and backend-emission root/HWIR/RTL joins: positive/mismatch/status conditional verified");

    const string validatorRootId = "validator-digest-root";
    const string validatorDesignArtifactId = "csharp-hls-design-validator-digest-root";
    const string validatorCanonicalSha = "19171f11b731d2dbec1c8b8bdaaad34b723cb9ae531362efcc2af05d1815fbd2";
    const string validatorDigestSha = "26bb41a818991f82910bcb5ec350bdfb63f64773393ad638a5f716a3b8e1b40a";
    const string validatorPreviewSha = "528743dd0399f5e999072969f189f1d024f4fdf1b7c7cebadbecd2197ffdffc1";
    const string validatorManifestSha = "123abc5a123abc5a123abc5a123abc5a123abc5a123abc5a123abc5a123abc5a";
    JsonObject DigestDesignIndex(string rootValidatorDigest) => new()
    {
        ["schema"] = CSharpHlsDesignIndexCodecV1.Schema,
        ["roots"] = new JsonArray(new JsonObject
        {
            ["rootId"] = validatorRootId,
            ["designArtifactId"] = validatorDesignArtifactId,
            ["designArtifactSha256"] = validatorCanonicalSha,
            ["canonicalHwirSha256"] = validatorCanonicalSha,
            ["validatorDigest"] = rootValidatorDigest
        })
    };
    JsonObject validatorAtomic = new()
    {
        ["rootId"] = validatorRootId,
        ["canonicalHwirSha256"] = validatorCanonicalSha,
        ["hwir"] = new JsonObject { ["artifactId"] = validatorDesignArtifactId, ["sha256"] = validatorCanonicalSha },
        ["designIndex"] = new JsonObject { ["artifactId"] = "csharp-hls-design-index", ["sha256"] = string.Empty }
    };
    JsonObject validatorProducerReceipt = new()
    {
        ["manifestSha256"] = validatorManifestSha,
        ["hwir"] = new JsonObject
        {
            ["canonicalSha256"] = validatorCanonicalSha,
            ["validatorDigest"] = validatorDigestSha,
            ["artifactId"] = "hwir",
            ["previewSha256"] = validatorPreviewSha
        }
    };
    JsonObject validatorDesignIndex = DigestDesignIndex(validatorDigestSha);
    byte[] validatorDesignIndexBytes = JsonSerializer.SerializeToUtf8Bytes(validatorDesignIndex);
    string validatorDesignIndexSha = Sha(validatorDesignIndexBytes);
    validatorAtomic["designIndex"]!["sha256"] = validatorDesignIndexSha;
    JsonArray validatorDesignIndexManifest = new()
    {
        new JsonObject
        {
            ["id"] = "csharp-hls-design-index",
            ["kind"] = "candidateRunProvenance",
            ["relativePath"] = "design-index.json",
            ["sha256"] = validatorDesignIndexSha
        }
    };
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        validatorAtomic, validatorDesignIndexManifest, "designIndex", required: true);
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateProducerHwirDigestJoin(
        validatorProducerReceipt, validatorAtomic, validatorDesignIndex, validatorPreviewSha);

    JsonObject repinnedWrongValidatorIndex = DigestDesignIndex(new string('4', 64));
    byte[] repinnedWrongValidatorBytes = JsonSerializer.SerializeToUtf8Bytes(repinnedWrongValidatorIndex);
    string repinnedWrongValidatorSha = Sha(repinnedWrongValidatorBytes);
    validatorAtomic["designIndex"]!["sha256"] = repinnedWrongValidatorSha;
    validatorDesignIndexManifest[0]!["sha256"] = repinnedWrongValidatorSha;
    CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateAtomicArtifactPin(
        validatorAtomic, validatorDesignIndexManifest, "designIndex", required: true);
    bool repinnedWrongValidatorDigestRefused = false;
    try
    {
        CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateProducerHwirDigestJoin(
            validatorProducerReceipt, validatorAtomic, repinnedWrongValidatorIndex, validatorPreviewSha);
    }
    catch (InvalidDataException ex) when (ex.Message.Contains("validator digest does not match", StringComparison.Ordinal))
    {
        repinnedWrongValidatorDigestRefused = true;
    }
    Check(repinnedWrongValidatorDigestRefused,
        "retained producer receipt must refuse a wrong design-index validator digest even after design-index bytes and manifest SHA are recomputed");
    Console.WriteLine("CW-INT-05 retained handoff producer validator digest ↔ manifest-pinned design-index root: positive/repinned mismatch verified");
}

// Keep the receipt identity contract test independent of retained machine-local artifacts.
{
    const string HandoffV2 = "circuitweave.studio.csharp-hls-retained-live-handoff/v2";
    const string HandoffV3 = "circuitweave.studio.csharp-hls-retained-live-handoff/v3";
    const string LoaderTrust = "Smoke observation from StudioWorkspaceLoader; not an independent trust or provenance attestation.";
    Check(CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedRetainedHandoffSchema(HandoffV2) &&
        CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedRetainedHandoffSchema(HandoffV3) &&
        !CSharpHlsRetainedHandoffValidatorV1.Validator.IsSupportedRetainedHandoffSchema("circuitweave.studio.csharp-hls-retained-live-handoff/v1"),
        "retained handoff v2 compatibility and v3 support must be explicit");

    byte[] validPinnedJson = Encoding.UTF8.GetBytes("{\"schema\":\"fixture/v1\",\"nested\":{\"value\":1}}");
    _ = CSharpHlsRetainedHandoffValidatorV1.Validator.ParseObjectForSchema(validPinnedJson, "fixture", strictV3: true);
    byte[] duplicatePinnedJson = Encoding.UTF8.GetBytes("{\"schema\":\"fixture/v1\",\"nested\":{\"value\":1,\"value\":2}}");
    bool v3DuplicateRefused = false;
    try { _ = CSharpHlsRetainedHandoffValidatorV1.Validator.ParseObjectForSchema(duplicatePinnedJson, "fixture", strictV3: true); }
    catch (InvalidDataException ex) when (ex.Message.Contains("Duplicate JSON property", StringComparison.Ordinal)) { v3DuplicateRefused = true; }
    Check(v3DuplicateRefused, "v3 must refuse duplicate properties recursively in every parsed pinned JSON document");
    _ = CSharpHlsRetainedHandoffValidatorV1.Validator.ParseObjectForSchema(duplicatePinnedJson, "fixture", strictV3: false);
    Console.WriteLine("CW-INT-05 retained handoff parsed pinned JSON duplicate-key policy: v3 strict, v2 compatible");

    string req = new('1', 64), capture = new('2', 64), image = new('3', 64), source = new('4', 64), atomicSha = new('5', 64), producerSha = new('6', 64);
    JsonObject receipt = new()
    {
        ["schema"] = "circuitweave.studio.loader-acceptance/v1",
        ["status"] = "Accepted",
        ["trust"] = LoaderTrust,
        ["producer"] = new JsonObject
        {
            ["requestSha256"] = req, ["captureSha256"] = capture, ["producerImageSha256"] = image,
            ["producerSourceSnapshotSha256"] = source, ["atomicReceiptSha256"] = atomicSha, ["receiptSha256"] = producerSha
        }
    };
    byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(receipt);
    _ = CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateLoaderReceiptEnvelopeIdentity(receiptBytes, req, capture, image, source, atomicSha, producerSha);

    foreach ((string property, string expected) in new[]
    {
        ("requestSha256", req), ("captureSha256", capture), ("producerImageSha256", image),
        ("producerSourceSnapshotSha256", source), ("atomicReceiptSha256", atomicSha), ("receiptSha256", producerSha)
    })
    {
        JsonObject mutated = (JsonObject)receipt.DeepClone();
        mutated["producer"]![property] = new string('f', 64);
        bool refused = false;
        try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateLoaderReceiptEnvelopeIdentity(JsonSerializer.SerializeToUtf8Bytes(mutated), req, capture, image, source, atomicSha, producerSha); }
        catch (InvalidDataException ex) when (ex.Message.Contains("identity join failed", StringComparison.Ordinal)) { refused = true; }
        Check(refused, "loader receipt must refuse mutated producer identity pin " + property);
    }
    JsonObject wrongSchema = (JsonObject)receipt.DeepClone();
    wrongSchema["schema"] = "circuitweave.studio.loader-acceptance/v2";
    bool schemaRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateLoaderReceiptEnvelopeIdentity(JsonSerializer.SerializeToUtf8Bytes(wrongSchema), req, capture, image, source, atomicSha, producerSha); }
    catch (InvalidDataException ex) when (ex.Message.Contains("Unsupported Studio loader receipt schema", StringComparison.Ordinal)) { schemaRefused = true; }
    Check(schemaRefused, "unknown loader receipt schema must be refused");
    JsonObject unknownField = (JsonObject)receipt.DeepClone();
    unknownField["unexpected"] = true;
    bool fieldRefused = false;
    try { CSharpHlsRetainedHandoffValidatorV1.Validator.ValidateLoaderReceiptEnvelopeIdentity(JsonSerializer.SerializeToUtf8Bytes(unknownField), req, capture, image, source, atomicSha, producerSha); }
    catch (InvalidDataException ex) when (ex.Message.Contains("Unknown property", StringComparison.Ordinal)) { fieldRefused = true; }
    Check(fieldRefused, "unknown loader receipt field must be refused");
    Console.WriteLine("CW-INT-05 retained handoff v3 loader receipt identity: exact pins/schema verified; v2 supported");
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
