using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;

if (!OperatingSystem.IsLinux())
{
    Console.WriteLine("NOT RUN: native Roslyn sandbox tests require reviewed Linux x64 with delegated cgroup v2.");
    return 0;
}

if (LinuxRoslynGeneratorSandboxHost.ParseOptimizationLevel("debug") != OptimizationLevel.Debug ||
    LinuxRoslynGeneratorSandboxHost.ParseOptimizationLevel("release") != OptimizationLevel.Release)
    throw new InvalidOperationException("Pinned generator profile did not map Debug/Release to Roslyn options.");
bool unsupportedOptimizationRefused = false;
try { _ = LinuxRoslynGeneratorSandboxHost.ParseOptimizationLevel("fast"); }
catch (InvalidDataException) { unsupportedOptimizationRefused = true; }
if (!unsupportedOptimizationRefused)
    throw new InvalidOperationException("Unsupported generator optimization level was accepted.");
Console.WriteLine("PASS: pinned generator Debug/Release options and unsupported-mode refusal");

if (Environment.GetEnvironmentVariable("CW_ROSLYN_SANDBOX_RUN_NATIVE") != "1")
{
    Console.WriteLine("NOT RUN: set CW_ROSLYN_SANDBOX_RUN_NATIVE=1 on a qualified host.");
    return 0;
}

string? hostBudgetAttestationPath = Environment.GetEnvironmentVariable("CW_ROSLYN_SANDBOX_HOST_BUDGET_ATTESTATION_PATH");
string? hostBudgetAttestationSha256 = Environment.GetEnvironmentVariable("CW_ROSLYN_SANDBOX_HOST_BUDGET_ATTESTATION_SHA256");
if (string.IsNullOrWhiteSpace(hostBudgetAttestationPath) || string.IsNullOrWhiteSpace(hostBudgetAttestationSha256))
{
    Console.WriteLine("NOT RUN: trusted host-budget attestation path and externally pinned SHA-256 are required.");
    return 0;
}

int assertions = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    assertions++;
    Console.WriteLine("PASS: " + name);
}
string Sha(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
RoslynSandboxBlob Blob(string path, byte[] bytes) => new(path, bytes, Sha(bytes));
string runtimeRoot = Required("CW_ROSLYN_SANDBOX_RUNTIME_ROOT");
string driverRoot = Required("CW_ROSLYN_SANDBOX_DRIVER_ROOT");
string generatorPath = Required("CW_ROSLYN_SANDBOX_GENERATOR_PATH");
string cgroupRoot = Required("CW_ROSLYN_SANDBOX_CGROUP_ROOT");
string stagingRoot = Required("CW_ROSLYN_SANDBOX_STAGING_ROOT");
Directory.CreateDirectory(stagingRoot);
File.SetUnixFileMode(stagingRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

var seedOptions = new LinuxRoslynSandboxHostOptions(runtimeRoot, driverRoot,
    "CircuitWeave.RoslynSandbox.Linux.dll", "/usr/bin/bwrap", cgroupRoot, stagingRoot,
    new("roslyn", new string('0', 64)), new("runtime", new string('0', 64)),
    new("driver", new string('0', 64)), hostBudgetAttestationPath, hostBudgetAttestationSha256);
(string roslynSha, string runtimeSha, string driverSha) = LinuxRoslynGeneratorSandboxHost.ComputeConfiguredPins(seedOptions);
var options = seedOptions with
{
    ExpectedRoslyn = new RoslynSandboxPin("roslyn", roslynSha),
    ExpectedRuntime = new RoslynSandboxPin("runtime", runtimeSha),
    ExpectedDriver = new RoslynSandboxPin("driver", driverSha)
};
var host = new LinuxRoslynGeneratorSandboxHost(options);
Console.WriteLine($"HOST_PINS roslyn={roslynSha} runtime={runtimeSha} driver={driverSha}");
byte[] generator = await File.ReadAllBytesAsync(generatorPath);
string[] tpa = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
    .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries) ??
    throw new InvalidOperationException("Trusted platform reference inventory absent.");
RoslynSandboxBlob[] references = tpa.Select((path, index) => Blob(
    $"references/{index:D4}-{Path.GetFileName(path)}", File.ReadAllBytes(path))).ToArray();
SandboxProfile compilerProfile = new(
    "circuitweave.roslyn-generator-profile/v3", "Fixture.TargetAssembly", "dynamically-linked-library",
    "release", true, false, "15.0", "parse", "regular", "utf-8", "enable", false, [], []);
byte[] profile = JsonSerializer.SerializeToUtf8Bytes(compilerProfile);

RoslynGeneratorSandboxRequest BuildRequest(string additionalText, RoslynSandboxLimits? limits = null,
    byte[]? compilerProfileBytes = null, bool emptySource = false, byte[]? analyzerConfig = null,
    string? sourceVirtualPath = null, string? additionalVirtualPath = null, byte[]? embeddedPayload = null) => new(
    Blob("profile/csc.json", compilerProfileBytes ?? profile),
    [new RoslynSandboxBlob(emptySource ? "sources/Empty.cs" : "sources/Input.cs",
        emptySource ? [] : Encoding.UTF8.GetBytes("namespace Input; public static class Seed { public const int Value = 1; }"),
        Sha(emptySource ? [] : Encoding.UTF8.GetBytes("namespace Input; public static class Seed { public const int Value = 1; }")),
        sourceVirtualPath ?? (emptySource ? "sources/Empty.cs" : "sources/Input.cs"))],
    references,
    [Blob("analyzers/HostileGenerator.dll", generator)],
    [new RoslynSandboxBlob("additional/data.txt", Encoding.UTF8.GetBytes(additionalText), Sha(Encoding.UTF8.GetBytes(additionalText)), additionalVirtualPath ?? "additional/data.txt")],
    options.ExpectedRoslyn, options.ExpectedRuntime, options.ExpectedDriver,
    limits ?? new RoslynSandboxLimits(50_000, 100_000, 1L << 30, 64, 30_000, 16, 1L << 20, 4L << 20),
    analyzerConfig is null ? [] : [Blob("analyzer-configs/build.globalconfig", analyzerConfig)],
    embeddedPayload is null ? [] : [Blob("embedded/source.cs", embeddedPayload)]);

RoslynGeneratorSandboxRequest positiveRequest = BuildRequest("pinned-input-bytes");
RoslynGeneratorSandboxResult positive = await host.ExecuteAsync(positiveRequest);
RoslynSandboxValidation positiveValidation = RoslynSandboxReceiptVerifier.Validate(positiveRequest, positive);
Check(!positiveValidation.Refused && positive.ExitCode == 0 && positive.GeneratedSources.Length == 1,
    "pinned hostile GeneratorDriver produced bounded source under isolation");
Check(positive.Receipt.CgroupAttachedBeforeExec && positive.Receipt.DescendantsReaped &&
    positive.Receipt.NetworkDenied && positive.Receipt.InputsReadOnly && positive.Receipt.HostFilesystemsHidden,
    "supervisor reports enforced namespaces, mount policy, cgroup placement and cleanup");
RoslynGeneratorSandboxRequest emptySourceRequest = BuildRequest("pinned-input-bytes", emptySource: true);
RoslynGeneratorSandboxResult emptySourceResult = await host.ExecuteAsync(emptySourceRequest);
Check(emptySourceResult.ExitCode == 0 && emptySourceResult.GeneratedSources.Length == 1 &&
    !RoslynSandboxReceiptVerifier.Validate(emptySourceRequest, emptySourceResult).Refused,
    "native worker reads a zero-byte source under its empty-content SHA-256 pin");
byte[] globalConfigBytes = Encoding.UTF8.GetBytes("is_global = true\nbuild_property.FeatureFlag = enabled\n");
RoslynGeneratorSandboxRequest analyzerConfigRequest = BuildRequest("analyzer-config-probe", analyzerConfig: globalConfigBytes,
    sourceVirtualPath: @"C:\golden\src\VirtualInput.cs", additionalVirtualPath: @"C:\golden\config\data.txt");
RoslynGeneratorSandboxResult analyzerConfigResult = await host.ExecuteAsync(analyzerConfigRequest);
string analyzerConfigGenerated = analyzerConfigResult.GeneratedSources.Length == 1
    ? Encoding.UTF8.GetString(analyzerConfigResult.GeneratedSources[0].Bytes) : string.Empty;
Check(analyzerConfigResult.ExitCode == 0 && analyzerConfigGenerated.Contains("enabled", StringComparison.Ordinal) &&
    analyzerConfigGenerated.Contains(JsonSerializer.Serialize(@"C:\golden\src\VirtualInput.cs"), StringComparison.Ordinal) &&
    analyzerConfigGenerated.Contains(JsonSerializer.Serialize(@"C:\golden\config\data.txt"), StringComparison.Ordinal),
    "native generator receives pinned global analyzer-config option and original source/additional virtual paths");
SandboxProfile featureProfile = compilerProfile with
{
    Features = ["InterceptorsNamespaces=;Microsoft.Extensions.Validation.Generated"]
};
RoslynGeneratorSandboxRequest featureRequest = BuildRequest("feature-options-probe",
    compilerProfileBytes: JsonSerializer.SerializeToUtf8Bytes(featureProfile));
RoslynGeneratorSandboxResult featureResult = await host.ExecuteAsync(featureRequest);
string featureGenerated = featureResult.GeneratedSources.Length == 1
    ? Encoding.UTF8.GetString(featureResult.GeneratedSources[0].Bytes) : string.Empty;
Check(featureResult.ExitCode == 0 && featureGenerated.Contains(";Microsoft.Extensions.Validation.Generated", StringComparison.Ordinal),
    "native GeneratorDriver observes captured Csc parse feature key/value through CSharpParseOptions");
RoslynGeneratorSandboxRequest malformedAnalyzerConfigRequest = BuildRequest("pinned-input-bytes",
    analyzerConfig: Encoding.UTF8.GetBytes("is_global = true\n[*.cs]\nbuild_property.X = y\n"));
RoslynGeneratorSandboxResult malformedAnalyzerConfigResult = await host.ExecuteAsync(malformedAnalyzerConfigRequest);
Check(malformedAnalyzerConfigResult.ExitCode != 0 && malformedAnalyzerConfigResult.GeneratedSources.Length == 0 &&
    RoslynSandboxReceiptVerifier.Validate(malformedAnalyzerConfigRequest, malformedAnalyzerConfigResult).Refused,
    "unsupported section-based analyzer config refuses before generator execution");
RoslynGeneratorSandboxRequest embeddedRequest = BuildRequest("pinned-input-bytes",
    embeddedPayload: Encoding.UTF8.GetBytes("embedded source payload"));
RoslynGeneratorSandboxResult embeddedResult = await host.ExecuteAsync(embeddedRequest);
Check(embeddedRequest.EmbeddedFiles.Length == 1 && embeddedResult.ExitCode == 0 &&
    embeddedResult.GeneratedSources.Length == 1 &&
    RoslynSandboxReceiptVerifier.Validate(embeddedRequest, embeddedResult).EvidenceLevel == "StructuralOnly",
    "native v3 worker reads and pins embedded-source payload while keeping it outside GeneratorDriver inputs");
byte[] legacyProfile = JsonSerializer.SerializeToUtf8Bytes(compilerProfile with
{ Schema = "circuitweave.roslyn-generator-profile/v1" });
RoslynGeneratorSandboxRequest legacyProfileRequest = BuildRequest("pinned-input-bytes",
    compilerProfileBytes: legacyProfile);
RoslynGeneratorSandboxResult legacyProfileResult = await host.ExecuteAsync(legacyProfileRequest);
Check(legacyProfileResult.ExitCode != 0 && legacyProfileResult.GeneratedSources.Length == 0 &&
    RoslynSandboxReceiptVerifier.Validate(legacyProfileRequest, legacyProfileResult).Refused,
    "legacy generator profile schema refuses before candidate output");
byte[] debugOptionsProfile = JsonSerializer.SerializeToUtf8Bytes(compilerProfile with
{ OptimizationLevel = "debug" });
RoslynGeneratorSandboxRequest debugOptionsRequest = BuildRequest("pinned-input-bytes",
    compilerProfileBytes: debugOptionsProfile);
RoslynGeneratorSandboxResult debugOptionsResult = await host.ExecuteAsync(debugOptionsRequest);
Check(debugOptionsResult.ExitCode == 0 && debugOptionsResult.GeneratedSources.Length == 1 &&
    RoslynSandboxReceiptVerifier.Validate(debugOptionsRequest, debugOptionsResult).EvidenceLevel == "StructuralOnly",
    "captured Debug generator profile executes with matching Roslyn Debug compilation options");
byte[] unsupportedOptionsProfile = JsonSerializer.SerializeToUtf8Bytes(compilerProfile with
{ OptimizationLevel = "fast" });
RoslynGeneratorSandboxRequest unsupportedOptionsRequest = BuildRequest("pinned-input-bytes",
    compilerProfileBytes: unsupportedOptionsProfile);
RoslynGeneratorSandboxResult unsupportedOptionsResult = await host.ExecuteAsync(unsupportedOptionsRequest);
Check(unsupportedOptionsResult.ExitCode != 0 && unsupportedOptionsResult.GeneratedSources.Length == 0 &&
    RoslynSandboxReceiptVerifier.Validate(unsupportedOptionsRequest, unsupportedOptionsResult).Refused,
    "unsupported optimization mode refuses before candidate output");
Check(positive.GeneratedSources[0].HintName == "Generated.g.cs" &&
    Encoding.UTF8.GetString(positive.GeneratedSources[0].Bytes).Contains("pinned-input-bytes", StringComparison.Ordinal) &&
    positive.GeneratedSources[0].AnalyzerPath == positiveRequest.Analyzers.Single().SandboxRelativePath &&
    positive.GeneratedSources[0].AnalyzerSha256 == positiveRequest.Analyzers.Single().Sha256 &&
    positive.GeneratedSources[0].GeneratorTypeIdentity.Length > 0,
    "generated bytes bind hint, generator type and exact analyzer input SHA through bounded protocol");
RoslynGeneratorSandboxResult repeated = await host.ExecuteAsync(positiveRequest);
Check(repeated.ExitCode == 0 && repeated.GeneratedSources.Length == positive.GeneratedSources.Length &&
    repeated.GeneratedSources[0].HintName == positive.GeneratedSources[0].HintName &&
    repeated.GeneratedSources[0].Sha256 == positive.GeneratedSources[0].Sha256 &&
    repeated.GeneratedSources[0].Bytes.SequenceEqual(positive.GeneratedSources[0].Bytes),
    "same pinned request produces identical generated bytes on repeat");
RoslynGeneratorSandboxRequest forgedRequest = BuildRequest("forged-frame");
RoslynGeneratorSandboxResult forged = await host.ExecuteAsync(forgedRequest);
RoslynSandboxValidation forgedValidation = RoslynSandboxReceiptVerifier.Validate(forgedRequest, forged);
Check(forged.ExitCode == 0 && forged.GeneratedSources.Length == 1 &&
    forged.GeneratedSources[0].HintName == "Forged.g.cs" && !forgedValidation.Refused &&
    forgedValidation.EvidenceLevel == "StructuralOnly" &&
    forgedValidation.Execution == "NotEstablished" && forgedValidation.Admission == "NotAdmitted",
    "forged worker frame can pass structural checks but remains explicitly non-executed and not admitted");
RoslynGeneratorSandboxResult alteredReceipt = new(positive.RequestDigest, positive.ExitCode,
    positive.TimedOut, positive.Cancelled, positive.StandardOutputSha256, positive.StandardErrorSha256,
    positive.GeneratedSources, positive.Receipt with { NetworkDenied = false });
Check(RoslynSandboxReceiptVerifier.Validate(positiveRequest, alteredReceipt).Refused,
    "independent structural verifier refuses altered isolation receipt controls");

RoslynGeneratorSandboxRequest compileErrorRequest = BuildRequest("compile-error");
RoslynGeneratorSandboxResult compileError = await host.ExecuteAsync(compileErrorRequest);
Check(compileError.ExitCode != 0 && compileError.GeneratedSources.Length == 0 &&
    RoslynSandboxReceiptVerifier.Validate(compileErrorRequest, compileError).Refused,
    "generated compilation errors refuse before candidate outputs are returned");

RoslynGeneratorSandboxRequest pidsRequest = BuildRequest("pids-probe", new RoslynSandboxLimits(
    50_000, 100_000, 1L << 30, 32, 30_000, 16, 1L << 20, 4L << 20));
RoslynGeneratorSandboxResult pids = await host.ExecuteAsync(pidsRequest);
Check(pids.ExitCode == 0 && !RoslynSandboxReceiptVerifier.Validate(pidsRequest, pids).Refused,
    "process creation probe remains inside configured PID cgroup and is reaped");

RoslynGeneratorSandboxRequest memoryRequest = BuildRequest("memory-probe", new RoslynSandboxLimits(
    50_000, 100_000, 256L << 20, 32, 30_000, 16, 1L << 20, 4L << 20));
RoslynGeneratorSandboxResult memory = await host.ExecuteAsync(memoryRequest);
Check(memory.ExitCode != 0 && memory.Receipt.DescendantsReaped &&
    RoslynSandboxReceiptVerifier.Validate(memoryRequest, memory).Refused,
    "oversized managed allocation is contained and cannot produce a successful receipt");

RoslynSandboxLimits overflowLimits = new(50_000, 100_000, 1L << 30, 64,
    30_000, 16, 1L << 20, 64L << 10);
RoslynGeneratorSandboxRequest overflowRequest = BuildRequest("output-overflow", overflowLimits);
RoslynGeneratorSandboxResult overflow = await host.ExecuteAsync(overflowRequest);
Check(overflow.Receipt.DescendantsReaped && overflow.GeneratedSources.Length == 0 &&
    RoslynSandboxReceiptVerifier.Validate(overflowRequest, overflow).Refused,
    "stdout overflow kills the process group, bounds capture and refuses output");

RoslynGeneratorSandboxRequest timeoutRequest = BuildRequest("cpu-probe", new RoslynSandboxLimits(
    20_000, 100_000, 1L << 30, 32, 3_000, 16, 1L << 20, 4L << 20));
RoslynGeneratorSandboxResult timeout = await host.ExecuteAsync(timeoutRequest);
Check(timeout.TimedOut && timeout.Receipt.DescendantsReaped &&
    RoslynSandboxReceiptVerifier.Validate(timeoutRequest, timeout).Refused,
    "wall-timeout kills and reaps the complete isolated process group");

RoslynSandboxLimits cancellationLimits = new(20_000, 100_000, 1L << 30, 32,
    30_000, 16, 1L << 20, 4L << 20);
using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(1_500)))
{
    RoslynGeneratorSandboxRequest cancellationRequest = BuildRequest("cpu-probe", cancellationLimits);
    RoslynGeneratorSandboxResult cancelled = await host.ExecuteAsync(cancellationRequest, cancellation.Token);
    Check(cancelled.Cancelled && cancelled.Receipt.DescendantsReaped &&
        RoslynSandboxReceiptVerifier.Validate(cancellationRequest, cancelled).Refused,
        "caller cancellation kills and reaps the complete isolated process group");
}

var wrongPinHost = new LinuxRoslynGeneratorSandboxHost(options with
{
    ExpectedDriver = new RoslynSandboxPin("driver", new string('f', 64))
});
try
{
    await wrongPinHost.ExecuteAsync(positiveRequest);
    throw new InvalidOperationException("FAIL: wrong externally approved driver pin accepted.");
}
catch (InvalidOperationException error) when (error.Message.StartsWith("CW-ROS-SANDBOX-PIN:", StringComparison.Ordinal))
{
    Check(true, "externally approved driver pin drift refused before launch");
}

string impossibleCgroup = Path.Combine(stagingRoot, "not-a-delegated-cgroup");
Directory.CreateDirectory(impossibleCgroup);
var missingControllerHost = new LinuxRoslynGeneratorSandboxHost(options with { DelegatedCgroupRoot = impossibleCgroup });
try
{
    await missingControllerHost.ExecuteAsync(positiveRequest);
    throw new InvalidOperationException("FAIL: missing cgroup controllers accepted.");
}
catch (InvalidOperationException error) when (error.Message.StartsWith("CW-ROS-SANDBOX-CGROUP:", StringComparison.Ordinal))
{
    Check(true, "missing delegated cgroup controllers refuse before process launch");
}

Console.WriteLine($"ROSLYN LINUX SANDBOX TESTS PASS ({assertions}); output remains structurally validated, not issuer-authenticated or source-admitted.");
return 0;

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException("Missing required test host setting: " + name);

sealed record SandboxProfile(string Schema, string AssemblyName, string OutputKind, string OptimizationLevel,
    bool Deterministic, bool AllowUnsafe, string LanguageVersion, string DocumentationMode,
    string SourceKind, string SourceEncoding, string NullableMode, bool CheckOverflow, string[] Defines,
    string[] Features);
