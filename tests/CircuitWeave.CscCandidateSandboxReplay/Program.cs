using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.RoslynSandbox;
using CircuitWeave.RoslynSandbox.Linux;

if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Candidate sandbox replay is Linux-only.");
string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value : throw new InvalidOperationException("Missing required setting: " + name);
byte[] Read(string name) => File.ReadAllBytes(Required(name));
string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

string workspace = Required("CW_CANDIDATE_WORKSPACE");
byte[] index = Read("CW_CANDIDATE_INDEX");
byte[] cscProfile = Read("CW_CANDIDATE_CSC_PROFILE");
string primaryNode = Required("CW_CANDIDATE_PRIMARY_NODE");
var candidate = CscCandidateInputResolverV1.Resolve(new(
    workspace, index, Required("CW_CANDIDATE_INDEX_SHA256"), Required("CW_CANDIDATE_CLOSURE_SHA256"),
    cscProfile, Required("CW_CANDIDATE_CSC_PROFILE_SHA256"), primaryNode));
string commandNodeId = candidate.CommandNodeId;
var crosswalk = CscGeneratorProfileCrosswalkV1.Derive(candidate);
if (crosswalk.Profile is null || crosswalk.Status != "CandidateProfileDerived")
    throw new InvalidDataException("Captured primary Csc compiler profile is not supported: " + string.Join(",", crosswalk.Diagnostics));
byte[] profileBytes = CscGeneratorProfileCrosswalkV1.Serialize(crosswalk.Profile);
var profile = new RoslynSandboxBlob("profile/csc.json", profileBytes, Hash(profileBytes));
var limits = new RoslynSandboxLimits(
    MaxCpuQuotaMicros: 100_000,
    MaxCpuPeriodMicros: 100_000,
    MaxMemoryBytes: 4L * 1024 * 1024 * 1024,
    MaxProcesses: 128,
    MaxWallTimeMilliseconds: 30 * 60 * 1000,
    MaxGeneratedSourceCount: 4096,
    MaxGeneratedSourceBytes: 256L * 1024 * 1024,
    MaxOutputBytes: 16L * 1024 * 1024);
var seedOptions = new LinuxRoslynSandboxHostOptions(
    Required("CW_ROSLYN_SANDBOX_RUNTIME_ROOT"), Required("CW_ROSLYN_SANDBOX_DRIVER_ROOT"),
    "CircuitWeave.RoslynSandbox.Linux.dll", Required("CW_ROSLYN_SANDBOX_BWRAP"),
    Required("CW_ROSLYN_SANDBOX_CGROUP_ROOT"), Required("CW_ROSLYN_SANDBOX_STAGING_ROOT"),
    new("roslyn", new string('0', 64)), new("runtime", new string('0', 64)), new("driver", new string('0', 64)),
    Required("CW_ROSLYN_SANDBOX_HOST_BUDGET_ATTESTATION_PATH"),
    Required("CW_ROSLYN_SANDBOX_HOST_BUDGET_ATTESTATION_SHA256"));
(string roslynPin, string runtimePin, string driverPin) = LinuxRoslynGeneratorSandboxHost.ComputeConfiguredPins(seedOptions);
var options = seedOptions with
{
    ExpectedRoslyn = new("roslyn", roslynPin),
    ExpectedRuntime = new("runtime", runtimePin),
    ExpectedDriver = new("driver", driverPin)
};
var request = CscCandidateSandboxRequestFactoryV1.Create(candidate, profile,
    options.ExpectedRoslyn, options.ExpectedRuntime, options.ExpectedDriver, limits);
int? diagnosticAnalyzerFilter = null;
bool diagnosticCapturedSources = false;
if (Environment.GetEnvironmentVariable("CW_CANDIDATE_ANALYZER_FILTER") is { Length: > 0 } filterText)
{
    if (!int.TryParse(filterText, System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture, out int filterIndex) ||
        (uint)filterIndex >= (uint)request.Analyzers.Length)
        throw new InvalidDataException("Diagnostic analyzer filter is outside the captured analyzer list.");
    diagnosticAnalyzerFilter = filterIndex;
    diagnosticCapturedSources = Environment.GetEnvironmentVariable("CW_CANDIDATE_ANALYZER_FILTER_CAPTURED_SOURCES") == "1";
    RoslynSandboxBlob[] diagnosticSources;
    if (diagnosticCapturedSources)
        diagnosticSources = request.Sources.ToArray();
    else
    {
        byte[] diagnosticSource = "internal sealed class CandidateGeneratorProbe {}"u8.ToArray();
        diagnosticSources = [new RoslynSandboxBlob("sources/diagnostic-probe.cs", diagnosticSource,
            Hash(diagnosticSource), @"C:\diagnostic\CandidateGeneratorProbe.cs")];
    }
    request = new RoslynGeneratorSandboxRequest(request.Profile,
        diagnosticSources,
        request.References,
        [request.Analyzers[filterIndex]], request.AdditionalFiles,
        request.Roslyn, request.Runtime, request.Driver, request.Limits,
        request.AnalyzerConfigs, request.EmbeddedFiles);
}
var expected = candidate.GeneratedWitnesses.Select(row => row.Sha256).Order(StringComparer.Ordinal).ToArray();
long expectedGeneratedBytes = candidate.GeneratedWitnesses.Sum(row => row.ByteCount);
// The resolver result retains every captured input buffer. The request owns its immutable
// copies, so release the candidate before starting the second process under WSL memory limits.
candidate = null!;
GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
var host = new LinuxRoslynGeneratorSandboxHost(options);
RoslynGeneratorSandboxResult result = await host.ExecuteAsync(request);
RoslynSandboxValidation validation = RoslynSandboxReceiptVerifier.Validate(request, result);
var actual = result.GeneratedSources.Select(row => row.Sha256).Order(StringComparer.Ordinal).ToArray();
bool byteMultisetMatches = expected.SequenceEqual(actual, StringComparer.Ordinal);
var output = new
{
    schema = "circuitweave.csc-candidate-generator-replay/v1",
    state = "CandidateOnly",
    commandNodeId,
    diagnosticAnalyzerFilter,
    diagnosticCompilation = diagnosticAnalyzerFilter is null ? "captured" :
        diagnosticCapturedSources ? "captured-sources-single-analyzer" : "minimal-source-single-analyzer",
    requestSchema = request.Schema,
    requestDigest = request.RequestDigest,
    compilerProfileSha256 = profile.Sha256,
    compilerProfile = crosswalk.Profile,
    optionInventory = new { crosswalk.PathMapOptions, crosswalk.EmitterOnlyOptions,
        crosswalk.GeneratorRelevantUnmodeledOptions },
    rowCounts = new
    {
        sources = request.Sources.Length, references = request.References.Length,
        analyzers = request.Analyzers.Length, additional = request.AdditionalFiles.Length,
        analyzerConfigs = request.AnalyzerConfigs.Length, embedded = request.EmbeddedFiles.Length,
        capturedGenerated = expected.Length, replayGenerated = actual.Length
    },
    analyzerInputs = request.Analyzers.Select((row, ordinal) => new
    {
        ordinal,
        row.VirtualPath,
        row.Sha256
    }).ToArray(),
    process = new { result.ExitCode, result.TimedOut, result.Cancelled },
    observed = new
    {
        expectedGeneratedBytes,
        sandboxChildExitCode = result.SandboxChildExitCode,
        capturedOutputBytes = result.Receipt.OutputBytes,
        cgroupAttached = result.Receipt.CgroupAttachedBeforeExec,
        descendantsReaped = result.Receipt.DescendantsReaped,
        outputBoundEnforced = result.Receipt.OutputBoundEnforced,
        workerCompleted = result.Receipt.Completed
    },
    generatedByteMultisetMatchesCapturedRows = byteMultisetMatches,
    generated = result.GeneratedSources.Select(row => new { row.HintName, row.Length, row.Sha256 }).ToArray(),
    resultEvidenceLevel = validation.EvidenceLevel,
    resultRefused = validation.Refused,
    workerDiagnosticCode = result.WorkerDiagnosticCode,
    resultDiagnostics = validation.Diagnostics,
    execution = "NotEstablished",
    provenance = "NotEstablished",
    admission = "NotAdmitted",
    limitations = new[]
    {
        "The worker protocol frame is not authenticated and a generator can forge stdout.",
        "The candidate is from the already staged current-Core closure; this run does not read the Golden checkout.",
        "The compilation profile is crosswalked from Csc argv but emitter-only options are not reproduced by GeneratorDriver."
    }
};
Console.WriteLine("CW-CANDIDATE-REPLAY:" + JsonSerializer.Serialize(output));
return result.ExitCode == 0 && !result.TimedOut && !result.Cancelled ? 0 : 1;

