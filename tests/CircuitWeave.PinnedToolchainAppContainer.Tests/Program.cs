using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("SKIP Windows AppContainer is required.");
    return 0;
}

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: CircuitWeave.PinnedToolchainAppContainer.Tests <manifest.json> <dotnet-root> <manifest-sha256>");
    return 2;
}

string manifestPath = Path.GetFullPath(args[0]);
string sourceRoot = Path.GetFullPath(args[1]);
string manifestSha256 = args[2];
if (!File.Exists(manifestPath) || !Directory.Exists(sourceRoot) || !IsSha256(manifestSha256))
    throw new InvalidDataException("Manifest, source root, or external manifest SHA-256 is invalid.");

byte[] manifestBytes = File.ReadAllBytes(manifestPath);
if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(manifestBytes), Convert.FromHexString(manifestSha256)))
    throw new InvalidDataException("Manifest bytes differ from the supplied external SHA-256.");

WindowsAppContainerProcessHostV1.SandboxLease lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
string root = lease.Path;
string toolchainRoot = Path.Combine(root, "toolchain");
string working = Path.Combine(root, "working");
string scratch = Path.Combine(root, "scratch");
string temp = Path.Combine(root, "temp");
string localAppData = Path.Combine(root, "local-app-data");
string userProfile = Path.Combine(root, "user-profile");
Directory.CreateDirectory(toolchainRoot);
Directory.CreateDirectory(working);
Directory.CreateDirectory(scratch);
Directory.CreateDirectory(temp);
Directory.CreateDirectory(localAppData);
Directory.CreateDirectory(userProfile);

CscPinnedToolchainStagerV1.Result staging = CscPinnedToolchainStagerV1.Stage(new(
    manifestBytes, manifestSha256, sourceRoot, root, toolchainRoot));
if (staging.Status != "CandidateOnly" || staging.SourcePinsVerified != "Passed" ||
    staging.DestinationPinsVerified != "Passed")
    throw new InvalidDataException("Pinned .NET/Roslyn toolchain staging was refused: " + string.Join(";", staging.Diagnostics));

CscPinnedToolchainStagerV1.StagedFile host = staging.Files.Single(file =>
    file.Group == "host" && file.StageRelativePath.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase));
CscPinnedToolchainStagerV1.StagedFile compiler = staging.Files.Single(file =>
    file.Group == "roslyn" && file.StageRelativePath.Replace('\\', '/').EndsWith("/csc.dll", StringComparison.OrdinalIgnoreCase));
string hostPath = Under(toolchainRoot, host.StageRelativePath);
string compilerPath = Under(toolchainRoot, compiler.StageRelativePath);
string runtimeReferenceRelativePath = staging.Files.Single(file =>
    file.Group == "runtime" && file.StageRelativePath.Replace('\\', '/').Equals(
        "shared/Microsoft.NETCore.App/11.0.0/System.Runtime.dll", StringComparison.OrdinalIgnoreCase)).StageRelativePath;
string runtimeReferencePath = Under(toolchainRoot, runtimeReferenceRelativePath);
string coreLibraryPath = Under(toolchainRoot, "shared/Microsoft.NETCore.App/11.0.0/System.Private.CoreLib.dll");
if (!File.Exists(hostPath) || !File.Exists(compilerPath))
    throw new FileNotFoundException("Staged .NET host or Csc compiler DLL is missing.");
if (!File.Exists(runtimeReferencePath) || !File.Exists(coreLibraryPath))
    throw new FileNotFoundException("Staged .NET runtime System.Runtime.dll or System.Private.CoreLib.dll is missing.");

byte[] syntheticSource = "public static class CircuitWeaveAppContainerFixture { public static int Value() => 42; }\n"u8.ToArray();
string syntheticSourcePath = Path.Combine(working, "CircuitWeaveAppContainerFixture.cs");
File.WriteAllBytes(syntheticSourcePath, syntheticSource);
string syntheticOutputPath = Path.Combine(scratch, "CircuitWeaveAppContainerFixture.dll");

WindowsAppContainerProcessHostV1.Request request = new(
    lease,
    hostPath,
    ["exec", compilerPath, "-version"],
    working,
    ImmutableDictionary<string, string>.Empty
        .Add("DOTNET_ROOT", toolchainRoot)
        .Add("DOTNET_ROOT_X64", toolchainRoot)
        .Add("DOTNET_MULTILEVEL_LOOKUP", "0")
        .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1"),
    [new(toolchainRoot), new(working)],
    [new(scratch), new(temp), new(localAppData), new(userProfile)],
    TimeoutSeconds: 30,
    JobMemoryLimitBytes: 1024L * 1024 * 1024);

WindowsAppContainerProcessHostV1.Result versionExecution;
WindowsAppContainerProcessHostV1.Result compileExecution;
try
{
    versionExecution = WindowsAppContainerProcessHostV1.Run(request);
    if (versionExecution.Status != "CandidateOnly" || versionExecution.ExitCode != 0)
        throw new InvalidOperationException("Staged pinned Csc version probe failed.");

    WindowsAppContainerProcessHostV1.Request compileRequest = request with
    {
        Arguments =
        [
            "exec", compilerPath, "/noconfig", "/nostdlib+", "/deterministic+", "/target:library",
            "/debug-", "/out:" + syntheticOutputPath, "/reference:" + runtimeReferencePath,
            "/reference:" + coreLibraryPath, syntheticSourcePath
        ]
    };
    compileExecution = WindowsAppContainerProcessHostV1.Run(compileRequest);
}
finally
{
    lease.Close();
}

byte[]? syntheticPe = File.Exists(syntheticOutputPath) ? File.ReadAllBytes(syntheticOutputPath) : null;
string? syntheticPeSha256 = syntheticPe is { Length: > 0 }
    ? Convert.ToHexStringLower(SHA256.HashData(syntheticPe)) : null;
bool syntheticCompilePassed = compileExecution.Status == "CandidateOnly" && compileExecution.ExitCode == 0 &&
    syntheticPe is { Length: > 0 };
bool cleanupPassed = versionExecution.AppContainerProfileDeleted && versionExecution.JobClosed && versionExecution.AclsRestored &&
    compileExecution.AppContainerProfileDeleted && compileExecution.JobClosed && compileExecution.AclsRestored;

var receipt = new
{
    Schema = "circuitweave.pinned-toolchain-appcontainer-probe/v1",
    Status = staging.Status == "CandidateOnly" && versionExecution.Status == "CandidateOnly" &&
        versionExecution.ExitCode == 0 && syntheticCompilePassed
        ? "CandidateOnly" : "Refused",
    ManifestSha256 = staging.ManifestSha256,
    ToolchainFiles = staging.FileCount,
    ToolchainBytes = staging.TotalBytes,
    ToolchainSourcePins = staging.SourcePinsVerified,
    ToolchainDestinationPins = staging.DestinationPinsVerified,
    CompilerSha256 = compiler.Sha256,
    Isolation = compileExecution.Isolation,
    VersionProbeExitCode = versionExecution.ExitCode,
    SyntheticCompile = syntheticCompilePassed ? "Passed" : "Failed",
    SyntheticSourceSha256 = Convert.ToHexStringLower(SHA256.HashData(syntheticSource)),
    SyntheticOutputBytes = syntheticPe?.Length ?? 0,
    SyntheticOutputSha256 = syntheticPeSha256,
    CompileExitCode = compileExecution.ExitCode,
    TimedOut = versionExecution.TimedOut || compileExecution.TimedOut,
    AppContainerProfileDeleted = versionExecution.AppContainerProfileDeleted && compileExecution.AppContainerProfileDeleted,
    JobClosed = versionExecution.JobClosed && compileExecution.JobClosed,
    AclsRestored = versionExecution.AclsRestored && compileExecution.AclsRestored,
    Provenance = "NotEstablished",
    GoldenExecution = "NotRun",
    IndependentVerification = "NotEstablished",
    Admission = "NotAdmitted",
    SandboxRoot = root,
    Diagnostics = staging.Diagnostics.AddRange(versionExecution.Diagnostics).AddRange(compileExecution.Diagnostics)
};
Console.WriteLine(JsonSerializer.Serialize(receipt));
return receipt.Status == "CandidateOnly" && cleanupPassed ? 0 : 1;

static string Under(string root, string relative)
{
    string fullRoot = Path.GetFullPath(root);
    string full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
    if (!full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Stager returned a path outside its root.");
    return full;
}

static bool IsSha256(string value) => value.Length == 64 && value.All(character =>
    character is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
