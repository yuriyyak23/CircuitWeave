using System.Collections.Immutable;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Bindings;
using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.HWIR;

if (args.Length == 1 && args[0] == "exact-file-grant-policy-probe")
    return ExactFileGrantPolicyProbe();

if (args.Length == 9 && args[0] == "capture-project-probe")
{
    string captureOutputPath = args[5];
    string captureReceiptPath = args[8];
    try
    {
        CSharpHlsProjectCaptureResultV1 capturedProject = CSharpHlsProjectCaptureV1.Capture(
            args[1], args[2], args[3], args[4], CSharpHlsRequestReaderV2.BuildSdkVersion, args[6], args[7]);
        byte[] capturedProjectBytes = JsonSerializer.SerializeToUtf8Bytes(capturedProject,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
        if (capturedProjectBytes.Length > CSharpHlsRequestReaderV2.MaxRequestBytes || File.Exists(captureOutputPath))
            throw new InvalidDataException("Project capture output is oversized or already exists.");
        File.WriteAllBytes(captureOutputPath, capturedProjectBytes);
        byte[] captureReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-sdk-project-capture-probe/v1", status = "Captured",
            schemaVersion = capturedProject.SchemaVersion, captureStatus = capturedProject.Status,
            capturedProject.Coverage, capturedProject.TargetFramework, capturedProject.Configuration,
            capturedProject.SdkVersion, capturedProject.ProjectSha256,
            sourceCount = capturedProject.Snapshot.Sources.Count,
            metadataReferenceCount = capturedProject.Snapshot.MetadataReferences.Count,
            captureBytes = capturedProjectBytes.Length,
            captureSha256 = Convert.ToHexStringLower(SHA256.HashData(capturedProjectBytes))
        });
        File.WriteAllBytes(captureReceiptPath, captureReceiptBytes);
        return 0;
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
        ArgumentException or System.Xml.XmlException or JsonException or InvalidOperationException)
    {
        byte[] refusedReceipt = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-sdk-project-capture-probe/v1", status = "Refused",
            code = "CWHLS3001", exceptionType = ex.GetType().Name,
            message = ex.Message.Length <= 4096 ? ex.Message : ex.Message[..4096],
            temp = Environment.GetEnvironmentVariable("TEMP"), tmp = Environment.GetEnvironmentVariable("TMP"),
            resolvedTemp = Path.GetTempPath(), localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA")
        });
        File.WriteAllBytes(captureReceiptPath, refusedReceipt);
        return 2;
    }
}

if (args.Length > 0 && args[0] is "appcontainer-probe" or "appcontainer-sleep-probe" or
    "appcontainer-file-write-probe" or "appcontainer-file-write-fail-probe" or "appcontainer-alias-probe" or
    "appcontainer-root-anchor-probe")
{
    try { return Probe(args[0], args[1..]); }
    catch (Exception ex)
    {
        if (args[0] == "appcontainer-root-anchor-probe" && args.Length >= 3)
        {
            try { File.WriteAllText(args[2], JsonSerializer.Serialize(new { probeException = ex.ToString() })); } catch { }
        }
        string? result = Environment.GetEnvironmentVariable("CW_PROBE_RESULT");
        if (!string.IsNullOrEmpty(result))
        {
            try { File.WriteAllText(result, JsonSerializer.Serialize(new { topLevelException = ex.ToString() })); } catch { }
        }
        return 97;
    }
}
string outside = string.Empty;
if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("SKIP Windows-only AppContainer probe.");
    return 0;
}

string host = Environment.GetEnvironmentVariable("CW_TEST_DOTNET_HOST") ?? @"C:\Program Files\dotnet\dotnet.exe";
if (!File.Exists(host)) throw new FileNotFoundException("A .NET host is required to stage the isolated probe.", host);
string systemDotnet = Path.GetDirectoryName(host)!;
string runtime = Path.Combine(systemDotnet, "shared", "Microsoft.NETCore.App", Environment.Version.ToString());
string[] fxr = Directory.GetDirectories(Path.Combine(systemDotnet, "host", "fxr"));
if (!Directory.Exists(runtime) || fxr.Length == 0) throw new DirectoryNotFoundException("Matching .NET hostfxr/runtime files are required.");

string? runArtifactsDirectory = null;
if (Environment.GetEnvironmentVariable("CW_RUN_8080_OFFLINE_RESTORE") == "1")
{
    string artifactRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "csharp-hls"));
    runArtifactsDirectory = Path.Combine(artifactRoot, "runs", DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(runArtifactsDirectory);
    Environment.SetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR", runArtifactsDirectory);
    Console.WriteLine("APP_CONTAINER_8080_RUN_ARTIFACTS " + runArtifactsDirectory);
}

var lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
string root = lease.Path;
string privateRootAcl = GetDirectoryAclSddl(root);
string currentUserSid = WindowsIdentity.GetCurrent().User?.Value ?? throw new InvalidDataException("Current user SID missing.");
if (!HasPrivateSandboxAcl(root, currentUserSid))
    throw new InvalidOperationException("Fresh sandbox root does not have the expected protected private ACL: " + privateRootAcl);
Console.WriteLine("PASS fresh sandbox root has a protected DACL limited to its owner and SYSTEM.");
string tools = Path.Combine(root, "toolchain");
string app = Path.Combine(root, "app");
string output = Path.Combine(root, "output");
string temp = Path.Combine(root, "temp");
string localAppData = Path.Combine(root, "local-app-data");
string userProfile = Path.Combine(root, "user-profile");
Directory.CreateDirectory(tools);
Directory.CreateDirectory(app);
Directory.CreateDirectory(output);
Directory.CreateDirectory(temp);
Directory.CreateDirectory(localAppData);
Directory.CreateDirectory(userProfile);
TcpListener? listener = null;
string? outputJunction = null;
try
{
    File.Copy(host, Path.Combine(tools, "dotnet.exe"));
    CopyDirectory(fxr.OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out Version? version) ? version : new Version(0, 0)).First(),
        Path.Combine(tools, "host", "fxr", Path.GetFileName(fxr.OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out Version? version) ? version : new Version(0, 0)).First())));
    CopyDirectory(runtime, Path.Combine(tools, "shared", "Microsoft.NETCore.App", Environment.Version.ToString()));
    CopyDirectory(AppContext.BaseDirectory, app);

    string assembly = Path.Combine(app, "CircuitWeave.WindowsAppContainerHost.Tests.dll");
    if (!File.Exists(assembly)) throw new FileNotFoundException("Probe test assembly was not staged.", assembly);
    outside = Path.Combine(Path.GetDirectoryName(root)!, Path.GetFileName(root) + "-outside-write.txt");
    byte[] outsideBefore = Encoding.UTF8.GetBytes("outside sentinel " + Guid.NewGuid().ToString("N"));
    File.WriteAllBytes(outside, outsideBefore);
    listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    string probeResult = Path.Combine(output, "probe-result.json");
    outputJunction = Path.Combine(app, "authorized-output-junction");
    CreateJunction(outputJunction, output);
    var baseRequest = Request(lease, "appcontainer-probe", assembly, probeResult, outside, port, tools, app, output, temp, localAppData, userProfile);
    string rootAnchorResult = Path.Combine(output, "root-anchor-result.json");
    WindowsAppContainerProcessHostV1.Result rootAnchorRun = WindowsAppContainerProcessHostV1.Run(baseRequest with
    {
        Arguments = ["appcontainer-root-anchor-probe", root, rootAnchorResult, outside, outputJunction],
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        Environment = baseRequest.Environment.Add("CW_PROBE_JUNCTION_OUTPUT", outputJunction)
    });
    if (rootAnchorRun.Status != "CandidateOnly" || rootAnchorRun.ExitCode != 0 || !rootAnchorRun.AclsRestored ||
        !HasPrivateSandboxAcl(root, currentUserSid) || !File.Exists(rootAnchorResult))
        throw new InvalidOperationException("Sandbox anchor probe failed or its original private DACL was not restored: " +
            JsonSerializer.Serialize(rootAnchorRun) + "; probe=" +
            (File.Exists(rootAnchorResult) ? File.ReadAllText(rootAnchorResult) :
                File.Exists(probeResult) ? File.ReadAllText(probeResult) : "no probe diagnostic file"));
    using (JsonDocument rootAnchorDocument = JsonDocument.Parse(File.ReadAllBytes(rootAnchorResult)))
        if (!rootAnchorDocument.RootElement.GetProperty("attributesReadable").GetBoolean() ||
            !rootAnchorDocument.RootElement.GetProperty("directoryListingDenied").GetBoolean() ||
            !rootAnchorDocument.RootElement.GetProperty("boundaryAccepted").GetBoolean() ||
            !rootAnchorDocument.RootElement.GetProperty("boundaryEscapeDenied").GetBoolean() ||
            !rootAnchorDocument.RootElement.GetProperty("boundaryReparseDenied").GetBoolean())
            throw new InvalidOperationException("Sandbox anchor grant did not permit attributes-only traversal: " +
                rootAnchorDocument.RootElement);
    Console.WriteLine("PASS AppContainer can inspect the exact private sandbox-root attributes but cannot list it; root DACL is restored.");
    var ungrantedNuGetCache = baseRequest with
    {
        Environment = baseRequest.Environment.Add("NUGET_PACKAGES", Path.GetTempPath())
    };
    WindowsAppContainerProcessHostV1.Result ungrantedNuGetCacheResult = WindowsAppContainerProcessHostV1.Run(ungrantedNuGetCache);
    if (ungrantedNuGetCacheResult.Status != "Refused" || ungrantedNuGetCacheResult.ExitCode is not null ||
        ungrantedNuGetCacheResult.AppContainerProfileDeleted)
        throw new InvalidOperationException("Out-of-sandbox NUGET_PACKAGES environment path was not refused before process creation.");
    Console.WriteLine("PASS NUGET_PACKAGES environment path outside explicit sandbox read grants refused before launch.");
    var ungrantedProgramFiles = baseRequest with
    {
        Environment = baseRequest.Environment.Add("PROGRAMFILES(X86)", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86))
    };
    WindowsAppContainerProcessHostV1.Result ungrantedProgramFilesResult = WindowsAppContainerProcessHostV1.Run(ungrantedProgramFiles);
    if (ungrantedProgramFilesResult.Status != "Refused" || ungrantedProgramFilesResult.ExitCode is not null ||
        ungrantedProgramFilesResult.AppContainerProfileDeleted)
        throw new InvalidOperationException("Out-of-sandbox PROGRAMFILES(X86) environment path was not refused before process creation.");
    Console.WriteLine("PASS PROGRAMFILES(X86) environment path outside explicit sandbox read grants refused before launch.");
    var request = baseRequest with
    {
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        Environment = baseRequest.Environment.Add("CW_PROBE_JUNCTION_OUTPUT", outputJunction)
    };
    string leaseMarker = Path.Combine(root, ".cw-appcontainer-root-v1");
    string leaseNonce = File.ReadAllText(leaseMarker, Encoding.ASCII);
    WindowsAppContainerProcessHostV1.Result alteredLease;
    try
    {
        File.WriteAllText(leaseMarker, "altered", Encoding.ASCII);
        alteredLease = WindowsAppContainerProcessHostV1.Run(request);
    }
    finally { File.WriteAllText(leaseMarker, leaseNonce, Encoding.ASCII); }
    if (alteredLease.Status != "Refused" || alteredLease.Diagnostics.All(message => !message.Contains("marker is missing or altered", StringComparison.Ordinal)))
        throw new InvalidOperationException("Altered sandbox lease marker was not refused.");
    Console.WriteLine("PASS altered sandbox lease marker refused before launch.");
    WindowsAppContainerProcessHostV1.Result alteredRootAcl;
    try
    {
        DirectorySecurity changed = new DirectoryInfo(root).GetAccessControl(AccessControlSections.Access);
        changed.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(root).SetAccessControl(changed);
        alteredRootAcl = WindowsAppContainerProcessHostV1.Run(request);
    }
    finally
    {
        DirectorySecurity restore = new();
        restore.SetSecurityDescriptorSddlForm(privateRootAcl, AccessControlSections.Access);
        new DirectoryInfo(root).SetAccessControl(restore);
    }
    if (alteredRootAcl.Status != "Refused" || alteredRootAcl.Diagnostics.All(message => !message.Contains("Sandbox root ACL was altered", StringComparison.Ordinal)))
        throw new InvalidOperationException("Altered sandbox root ACL was not refused.");
    Console.WriteLine("PASS altered sandbox root ACL refused before launch and original DACL restored.");
    WindowsAppContainerProcessHostV1.Result unlistedJunction = WindowsAppContainerProcessHostV1.Run(
        request with { DirectoryJunctions = [] });
    if (unlistedJunction.Status != "Refused" || unlistedJunction.Diagnostics.All(message => !message.Contains("unlisted reparse point", StringComparison.Ordinal)))
        throw new InvalidOperationException("Unlisted sandbox junction was not refused.");
    Console.WriteLine("PASS unlisted sandbox junction refused without traversal.");
    WindowsAppContainerProcessHostV1.Result alteredJunctionTarget = WindowsAppContainerProcessHostV1.Run(
        request with { DirectoryJunctions = [new("app/authorized-output-junction", "temp")] });
    if (alteredJunctionTarget.Status != "Refused" || alteredJunctionTarget.Diagnostics.All(message => !message.Contains("exact declared sandbox target", StringComparison.Ordinal)))
        throw new InvalidOperationException("Junction resolving to an undeclared target was not refused.");
    Console.WriteLine("PASS junction with altered target refused.");
    var overlappingGrants = request with { ReadRoots = [new(tools), new(app), new(output)] };
    WindowsAppContainerProcessHostV1.Result overlap = WindowsAppContainerProcessHostV1.Run(overlappingGrants);
    if (overlap.Status != "Refused" || overlap.Diagnostics.All(message => !message.Contains("pairwise disjoint", StringComparison.Ordinal)))
        throw new InvalidOperationException("Overlapping read/write grant roots were not refused: " + string.Join(" | ", overlap.Diagnostics));
    Console.WriteLine("PASS overlapping read/write grant roots refused before launch.");

    string fileGrant = Path.Combine(app, "obj", "Release", "net11.0", "HybridCPU_ISE.dll");
    Directory.CreateDirectory(Path.GetDirectoryName(fileGrant)!);
    File.WriteAllText(fileGrant, "read-only compiler input tree", Encoding.ASCII);
    string originalFileSddl = GetFileAclSddl(fileGrant);
    string neighboringFile = Path.Combine(Path.GetDirectoryName(fileGrant)!, "neighboring-read-only.txt");
    File.WriteAllText(neighboringFile, "must remain read-only", Encoding.ASCII);
    string neighboringBefore = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(neighboringFile)));
    string fileProbeResult = Path.Combine(output, "file-write-probe.json");
    var fileProbeRequest = Request(lease, "appcontainer-file-write-probe", assembly,
        fileProbeResult, fileGrant, port, tools, app, output, temp, localAppData, userProfile) with
    {
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        FileWriteGrants = [new(fileGrant)]
    };
    WindowsAppContainerProcessHostV1.Result fileWrite = WindowsAppContainerProcessHostV1.Run(fileProbeRequest);
    if (fileWrite.Status != "Refused" || fileWrite.ExitCode is not null || fileWrite.TimedOut ||
        fileWrite.Diagnostics.All(message => !message.Contains("same-user process can create a hard-link alias", StringComparison.Ordinal)) ||
        File.Exists(fileProbeResult) || File.ReadAllText(fileGrant, Encoding.ASCII) != "read-only compiler input tree" ||
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(neighboringFile))) != neighboringBefore ||
        GetFileAclSddl(fileGrant) != originalFileSddl)
        throw new InvalidOperationException("Unsafe exact-file grant was not refused before child launch: " +
            string.Join(" | ", fileWrite.Diagnostics) + " | result=" + JsonSerializer.Serialize(fileWrite));
    Console.WriteLine("PASS exact-file ACL grant was refused before child launch; source and neighboring bytes stayed unchanged.");

    string fileFailureResult = Path.Combine(output, "file-write-failure-probe.json");
    var fileFailureRequest = Request(lease, "appcontainer-file-write-fail-probe", assembly,
        fileFailureResult, fileGrant, port, tools, app, output, temp, localAppData, userProfile) with
    {
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        FileWriteGrants = [new(fileGrant)]
    };
    WindowsAppContainerProcessHostV1.Result fileWriteFailure = WindowsAppContainerProcessHostV1.Run(fileFailureRequest);
    if (fileWriteFailure.Status != "Refused" || fileWriteFailure.ExitCode is not null || fileWriteFailure.TimedOut ||
        File.Exists(fileFailureResult) ||
        GetFileAclSddl(fileGrant) != originalFileSddl)
        throw new InvalidOperationException("Exact-file grant unexpectedly launched child or changed ACL: " +
            string.Join(" | ", fileWriteFailure.Diagnostics) + " | result=" + JsonSerializer.Serialize(fileWriteFailure));
    Console.WriteLine("PASS exact-file grant refused before a child can run or mutate ACLs.");

    string noGrantDirectory = Path.Combine(root, "no-grant");
    Directory.CreateDirectory(noGrantDirectory);
    string outsideReadFile = Path.Combine(noGrantDirectory, "outside-read-root.bin");
    File.WriteAllText(outsideReadFile, "must not be granted", Encoding.ASCII);
    WindowsAppContainerProcessHostV1.Result outsideFileGrant = WindowsAppContainerProcessHostV1.Run(
        fileProbeRequest with { FileWriteGrants = [new(outsideReadFile)] });
    if (outsideFileGrant.Status != "Refused" || outsideFileGrant.Diagnostics.All(message =>
            !message.Contains("inside exactly one read-only grant root", StringComparison.Ordinal)))
        throw new InvalidOperationException("Exact-file grant outside a read root was not refused.");
    Console.WriteLine("PASS exact file grant outside read root refused.");

    string hardLinkSentinel = Path.Combine(noGrantDirectory, "hardlink-outside-sentinel.bin");
    File.WriteAllText(hardLinkSentinel, "outside sentinel must stay unchanged", Encoding.ASCII);
    string hardLinkInside = Path.Combine(app, "obj", "Release", "net11.0", "hardlink-to-outside.bin");
    if (!Native.CreateHardLinkW(hardLinkInside, hardLinkSentinel, IntPtr.Zero))
        throw new InvalidOperationException("Could not create hard-link refusal fixture: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    string hardLinkBefore = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(hardLinkSentinel)));
    WindowsAppContainerProcessHostV1.Result hardLinkGrant = WindowsAppContainerProcessHostV1.Run(
        fileProbeRequest with { FileWriteGrants = [new(hardLinkInside)] });
    if (hardLinkGrant.Status != "Refused" || hardLinkGrant.Diagnostics.All(message =>
            !message.Contains("exactly one hard link", StringComparison.Ordinal)) ||
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(hardLinkSentinel))) != hardLinkBefore)
        throw new InvalidOperationException("Hard-linked outside sentinel was not safely refused: " +
            string.Join(" | ", hardLinkGrant.Diagnostics));
    Console.WriteLine("PASS hard-linked outside sentinel refused without changing bytes.");

    string raceGrant = Path.Combine(app, "obj", "Release", "net11.0", "grant-race-target.bin");
    File.WriteAllText(raceGrant, "race sentinel", Encoding.ASCII);
    string raceGrantOriginalAcl = GetFileAclSddl(raceGrant);
    string raceAlias = Path.Combine(noGrantDirectory, "grant-race-hardlink.bin");
    string raceMoved = raceGrant + ".replacement-probe";
    using (File.OpenHandle(raceGrant, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Write))
    {
        if (!Native.CreateHardLinkW(raceAlias, raceGrant, IntPtr.Zero))
            throw new InvalidOperationException("Hard-link race against an open file handle was not reproducible: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        File.Delete(raceAlias);
        bool renameBlocked = false;
        try { File.Move(raceGrant, raceMoved); }
        catch (IOException) { renameBlocked = true; }
        if (File.Exists(raceMoved)) File.Move(raceMoved, raceGrant);
        Console.WriteLine("PASS same-user hard-link creation while file handle is open; rename blocked=" + renameBlocked + ".");
    }
    WindowsAppContainerProcessHostV1.Result raceGrantRefusal = WindowsAppContainerProcessHostV1.Run(Request(lease,
        "appcontainer-sleep-probe", assembly, Path.Combine(output, "grant-race-sleep.json"),
        raceGrant, port, tools, app, output, temp, localAppData, userProfile) with
    {
        FileWriteGrants = [new(raceGrant)],
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    });
    if (raceGrantRefusal.Status != "Refused" || raceGrantRefusal.ExitCode is not null ||
        raceGrantRefusal.Diagnostics.All(message => !message.Contains("same-user process can create a hard-link alias", StringComparison.Ordinal)) ||
        GetFileAclSddl(raceGrant) != raceGrantOriginalAcl || File.Exists(raceAlias))
        throw new InvalidOperationException("Host did not fail closed after the Windows handle/link race reproduction: " +
            string.Join(" | ", raceGrantRefusal.Diagnostics));
    Console.WriteLine("PASS Windows permits hard-link creation while a file handle is open; host refuses exact-file ACL grants.");

    string missingWriteFile = Path.Combine(app, "obj", "Release", "net11.0", "missing-output.dll");
    WindowsAppContainerProcessHostV1.Result missingFileGrant = WindowsAppContainerProcessHostV1.Run(
        fileProbeRequest with { FileWriteGrants = [new(missingWriteFile)] });
    if (missingFileGrant.Status != "Refused" || missingFileGrant.Diagnostics.All(message =>
            !message.Contains("existing ordinary file", StringComparison.Ordinal)))
        throw new InvalidOperationException("Exact-file grant for a missing file was not refused.");
    Console.WriteLine("PASS exact file grant for nonexistent file refused.");

    string reparseTarget = Path.Combine(outputJunction, "file-grant-reparse-target.bin");
    File.WriteAllText(Path.Combine(output, "file-grant-reparse-target.bin"), "junction target", Encoding.ASCII);
    WindowsAppContainerProcessHostV1.Result junctionFileGrant = WindowsAppContainerProcessHostV1.Run(
        fileProbeRequest with { FileWriteGrants = [new(reparseTarget)] });
    if (junctionFileGrant.Status != "Refused" || junctionFileGrant.Diagnostics.All(message =>
            !message.Contains("inside or through a directory junction", StringComparison.Ordinal)))
        throw new InvalidOperationException("Exact-file grant through a directory junction was not refused.");
    Console.WriteLine("PASS exact file grant through a reparse junction refused.");

    string writeRootFile = Path.Combine(output, "file-grant-write-root-overlap.bin");
    File.WriteAllText(writeRootFile, "overlap", Encoding.ASCII);
    WindowsAppContainerProcessHostV1.Result writeRootFileGrant = WindowsAppContainerProcessHostV1.Run(
        fileProbeRequest with { FileWriteGrants = [new(writeRootFile)] });
    if (writeRootFileGrant.Status != "Refused" || writeRootFileGrant.Diagnostics.All(message =>
            !message.Contains("overlap a writable directory grant", StringComparison.Ordinal)))
        throw new InvalidOperationException("Exact-file grant overlapping a write root was not refused.");
    Console.WriteLine("PASS exact file grant overlapping write root refused.");

    WindowsAppContainerProcessHostV1.Result run = WindowsAppContainerProcessHostV1.Run(request);
    listener.Stop();
    listener = null;
    if (run.Status != "CandidateOnly" || run.ExitCode != 0 || run.TimedOut ||
        !run.AppContainerProfileDeleted || !run.JobClosed || !run.AclsRestored)
        throw new InvalidOperationException("AppContainer launch refused: " + string.Join(" | ", run.Diagnostics) + " | child=" + (File.Exists(probeResult) ? File.ReadAllText(probeResult) : "<no-result>") + " | result=" + JsonSerializer.Serialize(run));
    if (!File.Exists(probeResult)) throw new InvalidDataException("AppContainer probe did not create its authorized output.");
    using JsonDocument probe = JsonDocument.Parse(File.ReadAllBytes(probeResult));
    JsonElement result = probe.RootElement;
    if (!result.GetProperty("insideWriteSucceeded").GetBoolean() ||
        !result.GetProperty("outsideWriteDenied").GetBoolean() ||
        !result.GetProperty("outsideReadDenied").GetBoolean() ||
        !result.GetProperty("insideJunctionWriteSucceeded").GetBoolean() ||
        !result.GetProperty("loopbackDenied").GetBoolean())
        throw new InvalidOperationException("AppContainer policy probe failed: " + result.ToString());
    if (!SHA256.HashData(outsideBefore).SequenceEqual(SHA256.HashData(File.ReadAllBytes(outside))))
        throw new InvalidOperationException("Outside sentinel changed during AppContainer execution.");
    Console.WriteLine("PASS capability-free AppContainer: explicit junction write allowed; outside TEMP read/write and loopback denied.");
    Console.WriteLine("APP_CONTAINER_KNOWN_FOLDERS " + result.GetProperty("nugetEnvironment").GetRawText());
    Console.WriteLine("APP_CONTAINER_RESULT " + JsonSerializer.Serialize(run));

    using var sdkVersionProcess = new Process
    {
        StartInfo = new ProcessStartInfo(host, "--version")
        {
            WorkingDirectory = Directory.GetCurrentDirectory(),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        }
    };
    if (!sdkVersionProcess.Start()) throw new InvalidOperationException("Could not resolve the selected local .NET SDK version.");
    string sdkVersion = sdkVersionProcess.StandardOutput.ReadToEnd().Trim();
    string sdkVersionError = sdkVersionProcess.StandardError.ReadToEnd();
    sdkVersionProcess.WaitForExit();
    if (sdkVersionProcess.ExitCode != 0 || !Version.TryParse(sdkVersion, out _))
        throw new InvalidOperationException("Could not resolve selected .NET SDK version: " + sdkVersionError);
    string sdk = Path.Combine(systemDotnet, "sdk", sdkVersion);
    if (Environment.GetEnvironmentVariable("CW_RUN_SYNTHETIC_OFFLINE_RESTORE") == "1")
    {
    string stagedSdkRoot = Path.Combine(root, "staged-sdk-closure");
    Directory.CreateDirectory(stagedSdkRoot);
    var sdkPins = new List<CscOfflineRestoreClosureStagerV1.FilePin>();
    void PinFile(string sourcePath, string stagePath, string group)
    {
        string full = Path.GetFullPath(sourcePath);
        string sourceRelative = Path.GetRelativePath(Path.GetPathRoot(full)!, full).Replace('\\', '/');
        var info = new FileInfo(full);
        sdkPins.Add(new(group, sourceRelative, stagePath.Replace('\\', '/'), info.Length,
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(full)))));
    }
    void PinTree(string sourceDirectory, string stagePrefix, string group)
    {
        foreach (string file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
            PinFile(file, stagePrefix + "/" + Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/'), group);
    }
    string sdkManifest = Path.Combine(systemDotnet, "sdk-manifests", sdkVersion);
    string fxrSource = Directory.GetDirectories(Path.Combine(systemDotnet, "host", "fxr"))
        .OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out Version? version) ? version : new Version(0, 0)).First();
    string fxrVersion = Path.GetFileName(fxrSource);
    string runtimeSource = Path.Combine(systemDotnet, "shared", "Microsoft.NETCore.App", Environment.Version.ToString());
    string referencePackRoot = Path.Combine(systemDotnet, "packs", "Microsoft.NETCore.App.Ref");
    string referencePack = Directory.GetDirectories(referencePackRoot)
        .OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out Version? version) ? version : new Version(0, 0))
        .First(path => Directory.Exists(Path.Combine(path, "ref", "net" + Environment.Version.Major + ".0")));
    string referencePackVersion = Path.GetFileName(referencePack);
    PinFile(Path.Combine(systemDotnet, "dotnet.exe"), "dotnet.exe", "host");
    PinTree(fxrSource, "host/fxr/" + fxrVersion, "host");
    PinTree(sdk, "sdk/" + sdkVersion, "sdk");
    if (Directory.Exists(sdkManifest)) PinTree(sdkManifest, "sdk-manifests/" + sdkVersion, "sdk-manifest");
    PinTree(runtimeSource, "shared/Microsoft.NETCore.App/" + Environment.Version, "shared-framework");
    PinTree(referencePack, "packs/Microsoft.NETCore.App.Ref/" + referencePackVersion, "reference-pack");
    foreach (string frameworkPackName in new[] { "Microsoft.AspNetCore.App.Ref", "Microsoft.WindowsDesktop.App.Ref" })
    {
        string frameworkPack = Path.Combine(systemDotnet, "packs", frameworkPackName, Environment.Version.ToString());
        if (!Directory.Exists(frameworkPack))
            throw new DirectoryNotFoundException("Matching synthetic restore reference pack is required: " + frameworkPack);
        PinTree(frameworkPack, "packs/" + frameworkPackName + "/" + Environment.Version, "reference-pack");
    }
    string packageCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
    string seedPackage = Directory.EnumerateFiles(packageCache, "*.nupkg", SearchOption.AllDirectories).First();
    PinFile(seedPackage, "nuget/packages/.synthetic-seed/" + Path.GetFileName(seedPackage), "nuget-package");
    long pinnedBytes = sdkPins.Sum(pin => pin.Bytes);
    var sdkManifestPin = new CscOfflineRestoreClosureStagerV1.Manifest(CscOfflineRestoreClosureStagerV1.Schema,
        "CandidateOfflineRestoreClosurePin", sdkVersion, Environment.Version.ToString(), "x64", "nuget/packages",
        sdkPins.ToImmutableArray(), pinnedBytes);
    byte[] sdkManifestBytes = JsonSerializer.SerializeToUtf8Bytes(sdkManifestPin);
    CscOfflineRestoreClosureStagerV1.Result stagedSdk = CscOfflineRestoreClosureStagerV1.Stage(
        new(sdkManifestBytes, Convert.ToHexStringLower(SHA256.HashData(sdkManifestBytes)),
            Path.GetPathRoot(Path.GetFullPath(Path.Combine(systemDotnet, "dotnet.exe")))!, root, stagedSdkRoot));
    if (stagedSdk.Status != "CandidateOnly" || stagedSdk.FileCount != sdkPins.Count ||
        stagedSdk.DestinationPinsVerified != "Passed" || stagedSdk.ClosureCompleteness != "NotEstablished" ||
        stagedSdk.Provenance != "NotEstablished")
        throw new InvalidOperationException("Synthetic SDK closure staging failed: " + string.Join(" | ", stagedSdk.Diagnostics));
    PersistArtifact("CW_8080_SDK_MANIFEST_DEST", sdkManifestBytes);
    Console.WriteLine("PASS synthetic .NET SDK/reference pack/NuGet seed closure staged and rehashed; completeness/provenance remain NotEstablished.");
    string restoreProject = Path.Combine(root, "restore-input");
    Directory.CreateDirectory(restoreProject);
    string restoreObj = Path.Combine(output, "offline-restore-obj");
    string restorePackages = Path.Combine(output, "offline-restore-packages");
    string restoreLog = Path.Combine(output, "offline-restore.log");
    Directory.CreateDirectory(restoreObj);
    Directory.CreateDirectory(restorePackages);
    File.WriteAllText(Path.Combine(restoreProject, "RestoreProbe.csproj"),
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net" + Environment.Version.Major + ".0</TargetFramework></PropertyGroup></Project>", new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(restoreProject, "NuGet.Config"),
        "<configuration><packageSources><clear /></packageSources></configuration>", new UTF8Encoding(false));
    var restoreRequest = new WindowsAppContainerProcessHostV1.Request(lease,
        Path.Combine(stagedSdkRoot, "dotnet.exe"),
        ["restore", Path.Combine(restoreProject, "RestoreProbe.csproj"), "--configfile", Path.Combine(restoreProject, "NuGet.Config"),
            "--verbosity", "minimal", "-p:BaseIntermediateOutputPath=" + restoreObj + Path.DirectorySeparatorChar,
            "-p:MSBuildProjectExtensionsPath=" + restoreObj + Path.DirectorySeparatorChar,
            "-flp:logfile=" + restoreLog + ";verbosity=diagnostic"],
        restoreProject,
        ImmutableDictionary<string, string>.Empty
            .Add("DOTNET_ROOT", stagedSdkRoot).Add("DOTNET_ROOT_X64", stagedSdkRoot)
            .Add("DOTNET_MULTILEVEL_LOOKUP", "0").Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
            .Add("DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1")
            .Add("DOTNET_CLI_HOME", userProfile)
            .Add("USERPROFILE", userProfile).Add("APPDATA", userProfile)
            .Add("LOCALAPPDATA", localAppData).Add("TEMP", temp).Add("TMP", temp)
        .Add("PROGRAMFILES(X86)", stagedSdkRoot).Add("PROGRAMFILES", stagedSdkRoot)
            .Add("NUGET_PACKAGES", restorePackages),
        [new(stagedSdkRoot), new(restoreProject)], [new(output), new(temp), new(localAppData), new(userProfile)], 120, 1536L << 20);
    WindowsAppContainerProcessHostV1.Result restoreRun = WindowsAppContainerProcessHostV1.Run(restoreRequest);
    string assetsFile = Path.Combine(restoreObj, "project.assets.json");
    if (restoreRun.Status != "CandidateOnly" || restoreRun.ExitCode != 0 || restoreRun.TimedOut || !File.Exists(assetsFile) ||
        !restoreRun.AppContainerProfileDeleted || !restoreRun.JobClosed || !restoreRun.AclsRestored)
    {
        string restoreLogTail = File.Exists(restoreLog)
            ? string.Join(Environment.NewLine, File.ReadLines(restoreLog).TakeLast(35))
            : "<MSBuild diagnostic log was not created>";
        string preservedLog = Path.Combine(Path.GetTempPath(), "cw-offline-restore-failure-" + Guid.NewGuid().ToString("N") + ".log");
        if (File.Exists(restoreLog)) File.Copy(restoreLog, preservedLog);
        throw new InvalidOperationException("Synthetic offline restore failed in AppContainer: " +
            string.Join(" | ", restoreRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(restoreRun) +
            " | log=" + preservedLog + Environment.NewLine + restoreLogTail);
    }
    Console.WriteLine("PASS synthetic SDK restore completed offline inside capability-free AppContainer.");
    Console.WriteLine("APP_CONTAINER_OFFLINE_RESTORE_RESULT " + JsonSerializer.Serialize(new
    {
        restoreRun.Status, restoreRun.ExitCode, restoreRun.Isolation, restoreRun.Execution, restoreRun.Admission,
        manifestSha256 = stagedSdk.ManifestSha256, stagedSdk.FileCount, stagedSdk.TotalBytes,
        assetsBytes = new FileInfo(assetsFile).Length,
        assetsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(assetsFile))),
        stagedSdk.ClosureCompleteness, stagedSdk.Provenance
    }));
    if (Environment.GetEnvironmentVariable("CW_RUN_8080_OFFLINE_RESTORE") == "1")
    {
        string sourceSnapshot = Environment.GetEnvironmentVariable("CW_8080_SNAPSHOT") ??
            throw new InvalidOperationException("CW_8080_SNAPSHOT is required for the isolated 8080 restore.");
        string packageInput = Environment.GetEnvironmentVariable("CW_8080_PACKAGE") ??
            throw new InvalidOperationException("CW_8080_PACKAGE is required for the isolated 8080 restore.");
        string sourceTreeSha256 = ComputeTreeSha256(sourceSnapshot);
        string sandboxSource = Path.Combine(restoreProject, "8080-source");
        CopyDirectory(sourceSnapshot, sandboxSource);
        if (ComputeTreeSha256(sandboxSource) != sourceTreeSha256)
            throw new InvalidDataException("Copied 8080 source bytes differ from the frozen source snapshot.");
        string offlineFeed = Path.Combine(restoreProject, "offline-feed");
        Directory.CreateDirectory(offlineFeed);
        string feedPackage = Path.Combine(offlineFeed, Path.GetFileName(packageInput));
        string packageInputSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(packageInput)));
        File.Copy(packageInput, feedPackage);
        string feedPackageSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(feedPackage)));
        if (packageInputSha256 != feedPackageSha256)
            throw new InvalidDataException("Offline feed package bytes differ from the pinned input package.");
        string offlineConfig = Path.Combine(restoreProject, "8080-NuGet.Config");
        File.WriteAllText(offlineConfig, "<configuration><packageSources><clear /><add key=\"frozen-local\" value=\"" +
            System.Security.SecurityElement.Escape(offlineFeed) + "\" /></packageSources><packageSourceMapping><clear /></packageSourceMapping></configuration>",
            new UTF8Encoding(false));
        string projectPath = Path.Combine(sandboxSource, "emu8080.Core", "emu8080.Core.csproj");
        if (!File.Exists(projectPath)) throw new FileNotFoundException("Frozen emu8080.Core project was not found.", projectPath);
        // Keep restore outputs on the isolated build copy, beside the project, so
        // SDK capture can bind the exact project.assets.json without mutating the
        // frozen source snapshot or guessing a machine-local assets location.
        string projectObj = Path.Combine(sandboxSource, "emu8080.Core", "obj");
        string projectPackages = Path.Combine(output, "8080-restore-packages");
        string projectLog = Path.Combine(output, "8080-offline-restore.log");
        Directory.CreateDirectory(projectObj);
        Directory.CreateDirectory(projectPackages);
        string[] projectArgs =
        [
            "restore", projectPath, "--configfile", offlineConfig, "--verbosity", "minimal",
            "-p:BaseIntermediateOutputPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:MSBuildProjectExtensionsPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:RestorePackagesPath=" + projectPackages,
            "-p:NuGetAudit=false",
            "-flp:logfile=" + projectLog + ";verbosity=diagnostic"
        ];
        byte[] receiptRequest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-offline-restore-request/v1",
            sourceTreeSha256, packageInputSha256, stagedSdk.ManifestSha256,
            configSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(offlineConfig))),
            project = Path.GetRelativePath(restoreProject, projectPath).Replace('\\', '/'),
            arguments = projectArgs,
            network = "AppContainerCapabilityFree"
        });
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-restore-request.json"), receiptRequest);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-NuGet.Config"), File.ReadAllBytes(offlineConfig));
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "emu8080.Core.csproj"), File.ReadAllBytes(projectPath));
        }
        string requestSha256 = Convert.ToHexStringLower(SHA256.HashData(receiptRequest));
        var projectRestoreRequest = new WindowsAppContainerProcessHostV1.Request(lease,
            Path.Combine(stagedSdkRoot, "dotnet.exe"), projectArgs.ToImmutableArray(), stagedSdkRoot,
            ImmutableDictionary<string, string>.Empty
                .Add("DOTNET_ROOT", stagedSdkRoot).Add("DOTNET_ROOT_X64", stagedSdkRoot)
                .Add("DOTNET_MULTILEVEL_LOOKUP", "0").Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
                .Add("DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1")
                .Add("DOTNET_CLI_HOME", userProfile)
                .Add("USERPROFILE", userProfile).Add("APPDATA", userProfile)
                .Add("LOCALAPPDATA", localAppData).Add("TEMP", temp).Add("TMP", temp)
                .Add("PROGRAMFILES(X86)", stagedSdkRoot).Add("PROGRAMFILES", stagedSdkRoot)
                .Add("NUGET_PACKAGES", projectPackages),
            [new(stagedSdkRoot)], [new(restoreProject), new(output), new(temp), new(localAppData), new(userProfile)],
            120, 1536L << 20);
        WindowsAppContainerProcessHostV1.Result projectRestoreRun = WindowsAppContainerProcessHostV1.Run(projectRestoreRequest);
        string projectAssets = Path.Combine(projectObj, "project.assets.json");
        string restoredPackage = Path.Combine(projectPackages, "microsoft.extensions.logging.abstractions", "11.0.0",
            "microsoft.extensions.logging.abstractions.11.0.0.nupkg");
        if (projectRestoreRun.Status != "CandidateOnly" || projectRestoreRun.ExitCode != 0 || projectRestoreRun.TimedOut ||
            !File.Exists(projectAssets) || !File.Exists(restoredPackage) ||
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(restoredPackage))) != packageInputSha256 ||
            !projectRestoreRun.AppContainerProfileDeleted || !projectRestoreRun.JobClosed || !projectRestoreRun.AclsRestored)
        {
            string tail = File.Exists(projectLog) ? string.Join(Environment.NewLine, File.ReadLines(projectLog).TakeLast(40)) : "<no diagnostic log>";
            throw new InvalidOperationException("Isolated 8080 offline restore failed: " + JsonSerializer.Serialize(projectRestoreRun) +
                " | log=" + projectLog + Environment.NewLine + tail);
        }
        EnsureSnapshotFilesUnchanged(sourceSnapshot, sandboxSource, "after restore");
        PersistArtifact("CW_8080_ASSETS_DEST", File.ReadAllBytes(projectAssets));
        PersistArtifact("CW_8080_RESTORE_LOG_DEST", File.ReadAllBytes(projectLog));
        if (runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "project.assets.json"), File.ReadAllBytes(projectAssets));
        string buildOutput = Path.Combine(output, "8080-build-output");
        string buildLog = Path.Combine(output, "8080-build.log");
        string generatedOutput = Path.Combine(buildOutput, "generated");
        Directory.CreateDirectory(buildOutput);
        string[] buildArgs =
        [
            "build", projectPath, "--no-restore", "--configuration", "Release", "--verbosity", "diagnostic",
            "-p:BaseIntermediateOutputPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:MSBuildProjectExtensionsPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:BaseOutputPath=" + buildOutput + Path.DirectorySeparatorChar,
            "-p:OutputPath=" + Path.Combine(buildOutput, "Release", "net" + Environment.Version.Major + ".0") + Path.DirectorySeparatorChar,
            "-p:RestorePackagesPath=" + projectPackages,
            "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "-p:BuildProjectReferences=false",
            "-p:EmitCompilerGeneratedFiles=true", "-p:CompilerGeneratedFilesOutputPath=" + generatedOutput,
            "-flp:logfile=" + buildLog + ";verbosity=diagnostic"
        ];
        byte[] buildRequestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-build-request/v1", sourceTreeSha256, requestSha256,
            arguments = buildArgs, activeProcessLimit = 4, jobMemoryLimitBytes = 1536L << 20,
            network = "AppContainerCapabilityFree"
        });
        if (runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build-request.json"), buildRequestBytes);
        WindowsAppContainerProcessHostV1.Result buildRun = WindowsAppContainerProcessHostV1.Run(
            projectRestoreRequest with { Arguments = buildArgs.ToImmutableArray(), ActiveProcessLimit = 4 });
        if (buildRun.Status == "CandidateOnly" && buildRun.ExitCode == 0)
            EnsureSnapshotFilesUnchanged(sourceSnapshot, sandboxSource, "after build");
        if (runArtifactsDirectory is not null && File.Exists(buildLog))
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build.log"), File.ReadAllBytes(buildLog));
        if (File.Exists(buildLog)) PersistArtifact("CW_8080_BUILD_LOG_DEST", File.ReadAllBytes(buildLog));
        string builtAssembly = Path.Combine(buildOutput, "Release", "net" + Environment.Version.Major + ".0", "emu8080.Core.dll");
        if (File.Exists(builtAssembly)) PersistArtifact("CW_8080_ASSEMBLY_DEST", File.ReadAllBytes(builtAssembly));
        string[] generatedFiles = Directory.Exists(generatedOutput)
            ? Directory.EnumerateFiles(generatedOutput, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToArray()
            : [];
        var generatedRows = generatedFiles.Select(path => new
        {
            path = Path.GetRelativePath(generatedOutput, path).Replace('\\', '/'),
            bytes = new FileInfo(path).Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
        }).ToArray();
        byte[] generatedManifest = JsonSerializer.SerializeToUtf8Bytes(generatedRows);
        string generatedManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(generatedManifest));
        string? generatedDestination = Get8080DirectoryDestination("CW_8080_GENERATED_DEST", "generated");
        if (!string.IsNullOrWhiteSpace(generatedDestination))
        {
            foreach (string generatedFile in generatedFiles)
            {
                string relative = Path.GetRelativePath(generatedOutput, generatedFile);
                PersistArtifactTo(Path.Combine(generatedDestination, relative), File.ReadAllBytes(generatedFile));
            }
        }
        string cscInvocationLine = File.ReadLines(buildLog).FirstOrDefault(line => line.Contains("csc.exe /noconfig", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The diagnostic build log did not contain the actual Csc command line.");
        string cscCommandLine = cscInvocationLine[cscInvocationLine.IndexOf("csc.exe /noconfig", StringComparison.OrdinalIgnoreCase)..];
        cscCommandLine = Regex.Replace(cscCommandLine, @" \([^\r\n]*TaskId:\d+\)$", string.Empty, RegexOptions.CultureInvariant);
        byte[] cscCommandBytes = Encoding.UTF8.GetBytes(cscCommandLine);
        string cscCommandSha256 = Convert.ToHexStringLower(SHA256.HashData(cscCommandBytes));
        string[] cscArgv = Native.CommandLineToArgv(cscCommandLine);
        if (cscArgv.Length < 2 || !Path.GetFileName(cscArgv[0]).Equals("csc.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("CommandLineToArgvW did not produce the expected Csc argv.");
        byte[] cscArgvBytes = JsonSerializer.SerializeToUtf8Bytes(cscArgv);
        string cscArgvSha256 = Convert.ToHexStringLower(SHA256.HashData(cscArgvBytes));
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-command-line.txt"), cscCommandBytes);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-argv.json"), cscArgvBytes);
        }
        byte[] generatorObservationBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-generator-output-observation/v1",
            buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
            buildLogSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(buildLog))),
            buildLogArtifact = "8080-build.log",
            cscCommandSha256, cscArgvSha256,
            emitCompilerGeneratedFiles = true,
            outputDirectory = "8080-build-output/generated",
            status = generatedFiles.Length == 0 ? "ObservedZeroForThisRun" : "BytesCaptured",
            fileCount = generatedFiles.Length,
            totalBytes = generatedRows.Sum(row => row.bytes),
            generatedManifestSha256 = generatedManifestSha256,
            files = generatedRows
        });
        PersistArtifact("CW_8080_GENERATOR_OBSERVATION_DEST", generatorObservationBytes);
        string cscInputsDestination = Get8080DirectoryDestination("CW_8080_CSC_INPUTS_DEST", "csc-inputs") ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(cscInputsDestination))
            PersistArtifactTo(Path.Combine(cscInputsDestination, "csc-command-line.txt"), cscCommandBytes);
        var sourceInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
        foreach (string sourceArgument in cscArgv.Skip(1).Where(argument =>
                     argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                     !argument.StartsWith("/", StringComparison.Ordinal) && !argument.StartsWith("-", StringComparison.Ordinal)))
        {
            string sourceFile = Path.GetFullPath(Path.IsPathFullyQualified(sourceArgument)
                ? sourceArgument : Path.Combine(Path.GetDirectoryName(projectPath)!, sourceArgument));
            string inputPath;
            if (IsPathUnder(sourceFile, sandboxSource))
                inputPath = Path.GetRelativePath(sandboxSource, sourceFile).Replace('\\', '/');
            else if (IsPathUnder(sourceFile, projectObj))
                inputPath = "generated-msbuild/" + Path.GetRelativePath(projectObj, sourceFile).Replace('\\', '/');
            else
                throw new InvalidDataException("A Csc source input is outside the frozen project or declared generated-source tree: " + sourceFile);
            byte[] sourceBytes = File.ReadAllBytes(sourceFile);
            string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(sourceBytes));
            sourceInputRows.Add((inputPath, sourceBytes, sourceSha256));
            if (!string.IsNullOrWhiteSpace(cscInputsDestination))
                PersistArtifactTo(Path.Combine(cscInputsDestination, inputPath.Replace('/', Path.DirectorySeparatorChar)), sourceBytes);
        }
        if (sourceInputRows.Count == 0 || sourceInputRows.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sourceInputRows.Count)
            throw new InvalidDataException("Csc source input rows are empty or duplicate.");
        var sdkPinByStagePath = sdkPins.ToDictionary(pin => pin.StageRelativePath, StringComparer.OrdinalIgnoreCase);
        var metadataInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
        foreach (string referenceArgument in cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/reference:")))
        {
            if (referenceArgument is null) continue;
            string referencePath = Path.GetFullPath(referenceArgument);
            if (!IsPathUnder(referencePath, stagedSdkRoot))
                throw new InvalidDataException("Csc metadata reference is outside the frozen SDK closure: " + referencePath);
            string stageRelativePath = Path.GetRelativePath(stagedSdkRoot, referencePath).Replace('\\', '/');
            if (!sdkPinByStagePath.TryGetValue(stageRelativePath, out var metadataPin))
                throw new InvalidDataException("Csc metadata reference is absent from the external SDK closure manifest: " + stageRelativePath);
            byte[] metadataBytes = File.ReadAllBytes(referencePath);
            string metadataSha256 = Convert.ToHexStringLower(SHA256.HashData(metadataBytes));
            if (metadataBytes.LongLength != metadataPin.Bytes || metadataSha256 != metadataPin.Sha256)
                throw new InvalidDataException("Csc metadata bytes differ from the staged SDK closure pin: " + stageRelativePath);
            string metadataPath = "reference/" + stageRelativePath;
            metadataInputRows.Add((metadataPath, metadataBytes, metadataSha256));
            if (!string.IsNullOrWhiteSpace(cscInputsDestination))
                PersistArtifactTo(Path.Combine(cscInputsDestination, metadataPath.Replace('/', Path.DirectorySeparatorChar)), metadataBytes);
        }
        var analyzerInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
        foreach (string analyzerArgument in cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/analyzer:")))
        {
            if (analyzerArgument is null) continue;
            string analyzerPath = Path.GetFullPath(analyzerArgument);
            if (!IsPathUnder(analyzerPath, stagedSdkRoot))
                throw new InvalidDataException("Csc analyzer is outside the frozen SDK closure: " + analyzerPath);
            string stageRelativePath = Path.GetRelativePath(stagedSdkRoot, analyzerPath).Replace('\\', '/');
            if (!sdkPinByStagePath.TryGetValue(stageRelativePath, out var analyzerPin))
                throw new InvalidDataException("Csc analyzer is absent from the external SDK closure manifest: " + stageRelativePath);
            byte[] analyzerBytes = File.ReadAllBytes(analyzerPath);
            string analyzerSha256 = Convert.ToHexStringLower(SHA256.HashData(analyzerBytes));
            if (analyzerBytes.LongLength != analyzerPin.Bytes || analyzerSha256 != analyzerPin.Sha256)
                throw new InvalidDataException("Csc analyzer bytes differ from the staged SDK closure pin: " + stageRelativePath);
            string analyzerCapturePath = "analyzer/" + stageRelativePath;
            analyzerInputRows.Add((analyzerCapturePath, analyzerBytes, analyzerSha256));
            if (!string.IsNullOrWhiteSpace(cscInputsDestination))
                PersistArtifactTo(Path.Combine(cscInputsDestination, analyzerCapturePath.Replace('/', Path.DirectorySeparatorChar)), analyzerBytes);
        }
        string? defineValue = cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/define:"))
            .FirstOrDefault(value => value is not null);
        string[] cscDefines = defineValue is not null
            ? defineValue.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
            : [];
        if (metadataInputRows.Count == 0 || analyzerInputRows.Count == 0 || cscDefines.Length == 0)
            throw new InvalidDataException("Csc metadata, analyzer or define inputs were not completely captured.");
        byte[] cscInputsManifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-csc-input-capture/v1",
            buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
            buildLogSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(buildLog))),
            buildLogArtifact = "8080-build.log",
            cscCommandSha256, cscCommandArtifact = "csc-inputs/csc-command-line.txt",
            cscArgvSha256, cscArgvArtifact = "csc-argv.json",
            projectSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))),
            targetFramework = "net" + Environment.Version.Major + ".0", configuration = "Release",
            languageVersion = cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/langversion:"))
                .FirstOrDefault(value => value is not null),
            defines = cscDefines,
            nullable = "disabled-by-absence-of-nullable-option",
            implicitUsings = "disabled-by-absence-of-GlobalUsings.g.cs",
            outputType = "Library", compileItemMode = "SdkDefaults",
            compiler = new { path = "sdk/11.0.100/Roslyn/bincore/csc.exe", version = "5.12.0-1.26529.118" },
            generatedSources = new { status = generatedFiles.Length == 0 ? "ObservedZeroForThisRun" : "BytesCaptured", fileCount = generatedFiles.Length, generatedManifestSha256 },
            additionalFiles = cscArgv.Skip(1).Count(argument => GetOptionValue(argument, "/additionalfile:") is not null),
            sourceInputs = sourceInputRows.Select(row => new { row.Path, bytes = row.Bytes.Length, row.Sha256 }),
            metadataReferences = metadataInputRows.Select(row => new { row.Path, bytes = row.Bytes.Length, row.Sha256 }),
            analyzers = analyzerInputRows.Select(row => new { row.Path, bytes = row.Bytes.Length, row.Sha256 })
        });
        string cscInputsManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(cscInputsManifestBytes));
        PersistArtifact("CW_8080_CSC_INPUTS_MANIFEST_DEST", cscInputsManifestBytes);
        string? cscInputsDirectory = Get8080DirectoryDestination("CW_8080_CSC_INPUTS_DEST", "csc-inputs");
        if (cscInputsDirectory is not null)
            PersistArtifactTo(Path.Combine(cscInputsDirectory, "csc-input-capture.json"), cscInputsManifestBytes);
        string captureRunnerSource = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string captureRunnerSourceSha256 = ComputeTreeSha256(captureRunnerSource);
        string captureRunnerSandbox = Path.Combine(restoreProject, "circuitweave-capture-runner");
        CopyDirectory(captureRunnerSource, captureRunnerSandbox);
        if (ComputeTreeSha256(captureRunnerSandbox) != captureRunnerSourceSha256)
            throw new InvalidDataException("Staged Core project-capture runner bytes changed before AppContainer execution.");
        string captureRunnerAssembly = Path.Combine(captureRunnerSandbox, "CircuitWeave.WindowsAppContainerHost.Tests.dll");
        if (!File.Exists(captureRunnerAssembly))
            throw new FileNotFoundException("Core project-capture probe assembly was not built.", captureRunnerAssembly);
        string sdkReferencePack = Path.Combine(stagedSdkRoot, "packs", "Microsoft.NETCore.App.Ref", "11.0.0", "ref", "net11.0");
        string sdkProjectCapturePath = Path.Combine(output, "8080-sdk-project-capture.json");
        string sdkProjectCaptureReceiptPath = Path.Combine(output, "8080-sdk-project-capture-probe-receipt.json");
        string[] captureProjectArguments =
        [
            captureRunnerAssembly, "capture-project-probe", projectPath, "net11.0", "Release",
            sdkReferencePack, sdkProjectCapturePath, stagedSdkRoot, sandboxSource, sdkProjectCaptureReceiptPath
        ];
        byte[] captureProjectRequestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-sdk-project-capture-request/v1",
            sourceTreeSha256, projectSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))),
            restoreAssetsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets))),
            cscInputsManifestSha256, captureRunnerSourceSha256, sdkManifestSha256 = stagedSdk.ManifestSha256,
            targetFramework = "net11.0", configuration = "Release", arguments = captureProjectArguments,
            isolation = "AppContainerCapabilityFree", activeProcessLimit = 4, jobMemoryLimitBytes = 1536L << 20
        });
        string captureProjectRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(captureProjectRequestBytes));
        if (runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-sdk-project-capture-request.json"), captureProjectRequestBytes);
        WindowsAppContainerProcessHostV1.Result captureProjectRun = WindowsAppContainerProcessHostV1.Run(
            projectRestoreRequest with
            {
                Arguments = captureProjectArguments.ToImmutableArray(),
                WorkingDirectory = stagedSdkRoot,
                ActiveProcessLimit = 4
            });
        byte[]? sdkProjectCaptureProbeReceiptBytes = File.Exists(sdkProjectCaptureReceiptPath)
            ? File.ReadAllBytes(sdkProjectCaptureReceiptPath) : null;
        JsonDocument? sdkProjectCaptureProbeReceipt = sdkProjectCaptureProbeReceiptBytes is null
            ? null : JsonDocument.Parse(sdkProjectCaptureProbeReceiptBytes);
        string? sdkProjectCaptureProbeStatus = sdkProjectCaptureProbeReceipt?.RootElement.GetProperty("status").GetString();
        string? sdkProjectCaptureRefusalCode = sdkProjectCaptureProbeReceipt?.RootElement.TryGetProperty("code", out JsonElement refusalCode) == true
            ? refusalCode.GetString() : null;
        string? sdkProjectCaptureRefusalMessage = sdkProjectCaptureProbeReceipt?.RootElement.TryGetProperty("message", out JsonElement refusalMessage) == true
            ? refusalMessage.GetString() : null;
        bool sdkProjectCaptureCaptured = captureProjectRun.Status == "CandidateOnly" && captureProjectRun.ExitCode == 0 &&
            !captureProjectRun.TimedOut && sdkProjectCaptureProbeStatus == "Captured" && File.Exists(sdkProjectCapturePath) &&
            captureProjectRun.AppContainerProfileDeleted && captureProjectRun.JobClosed && captureProjectRun.AclsRestored;
        if (runArtifactsDirectory is not null && sdkProjectCaptureProbeReceiptBytes is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "sdk-project-capture-probe-receipt.json"), sdkProjectCaptureProbeReceiptBytes);
        byte[]? sdkProjectCaptureBytes = sdkProjectCaptureCaptured ? File.ReadAllBytes(sdkProjectCapturePath) : null;
        string? sdkProjectCaptureSha256 = sdkProjectCaptureBytes is null
            ? null : Convert.ToHexStringLower(SHA256.HashData(sdkProjectCaptureBytes));
        string? sdkProjectCaptureSchema = null;
        string? sdkProjectCaptureDisposition = null;
        int sdkProjectCaptureSourceCount = 0;
        bool? sdkProjectCscSourceSetMatches = null;
        if (sdkProjectCaptureBytes is not null)
        {
            using JsonDocument capturedProject = JsonDocument.Parse(sdkProjectCaptureBytes);
            JsonElement captureRoot = capturedProject.RootElement;
            sdkProjectCaptureSchema = captureRoot.GetProperty("schemaVersion").GetString();
            sdkProjectCaptureDisposition = captureRoot.GetProperty("status").GetString();
            string capturedProjectSha256 = captureRoot.GetProperty("projectSha256").GetString() ?? string.Empty;
            if (capturedProjectSha256 != Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))))
                throw new InvalidDataException("Core SDK project capture does not bind the exact restored project bytes.");
            JsonElement capturedSources = captureRoot.GetProperty("snapshot").GetProperty("sources");
            sdkProjectCaptureSourceCount = capturedSources.GetArrayLength();
            string[] graphSourcePins = capturedSources.EnumerateArray()
                .Select(source => (source.GetProperty("sha256").GetString() ?? string.Empty) + ":" +
                    Convert.FromBase64String(source.GetProperty("base64").GetString() ?? string.Empty).Length)
                .Order(StringComparer.Ordinal).ToArray();
            string[] cscSourcePins = sourceInputRows.Select(source => source.Sha256 + ":" + source.Bytes.Length)
                .Order(StringComparer.Ordinal).ToArray();
            sdkProjectCscSourceSetMatches = graphSourcePins.SequenceEqual(cscSourcePins, StringComparer.Ordinal);
            if (runArtifactsDirectory is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "sdk-project-capture.json"), sdkProjectCaptureBytes);
        }
        byte[] sdkProjectCaptureObservationBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-sdk-project-capture-observation/v1",
            requestSha256 = captureProjectRequestSha256, requestArtifact = "8080-sdk-project-capture-request.json",
            status = sdkProjectCaptureCaptured ? "Captured" : sdkProjectCaptureProbeStatus == "Refused" ? "Refused" : "NotRun",
            processHostStatus = captureProjectRun.Status, captureProjectRun.ExitCode, captureProjectRun.TimedOut,
            captureProjectRun.Isolation, captureProjectRun.Execution, captureProjectRun.Admission,
            captureProjectRun.AppContainerProfileDeleted, captureProjectRun.JobClosed, captureProjectRun.AclsRestored,
            captureRunnerSourceSha256, cscInputsManifestSha256, sourceTreeSha256,
            sdkProjectCaptureRefusalCode, sdkProjectCaptureRefusalMessage,
            sdkProjectCaptureArtifact = sdkProjectCaptureCaptured ? "sdk-project-capture.json" : null,
            sdkProjectCaptureSha256, sdkProjectCaptureSchema, sdkProjectCaptureDisposition,
            sdkProjectCaptureSourceCount, cscSourceRows = sourceInputRows.Count, sdkProjectCscSourceSetMatches,
            cscProcessObservation = "NotRun"
        });
        string sdkProjectCaptureObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(sdkProjectCaptureObservationBytes));
        if (runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "sdk-project-capture-observation.json"), sdkProjectCaptureObservationBytes);
        var sourceRowsForRoslyn = sourceInputRows.Select(row => (row.Path, row.Bytes, row.Sha256)).ToArray();
        var metadataRowsForRoslyn = metadataInputRows.Select(row => (row.Path, row.Bytes, row.Sha256)).ToArray();
        var pinnedRoslynInputs = new PinnedRoslynCandidateInputs("emu8080.Core/Utils.cs", "emu8080.Core",
            sourceRowsForRoslyn, metadataRowsForRoslyn, cscDefines, "Release", "net" + Environment.Version.Major + ".0",
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))), "ProjectEvaluated", "SdkDefaults",
            nullableMode: "disable", implicitUsingsMode: "disable",
            languageVersion: "15.0", outputType: "Library");
        const string getLowSelector = "emu8080.Core.Utils.GetLow(System.UInt16):System.Byte";
        var roslynToolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
            typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
        HardwareSourceRequest roslynRequest = pinnedRoslynInputs.CreateRequest(roslynToolchain, getLowSelector);
        HardwareBindingEntry roslynBinding = new()
        {
            BindingId = "8080-getlow-u16-candidate",
            Revision = 1,
            Status = HwBindingStatus.Proposed,
            Source = pinnedRoslynInputs.DescribeSource("C:\\Users\\Yuriy\\Desktop\\8080-emulator-net-master", "NotEstablished",
                "emu8080.Core.Utils", "GetLow", ["System.UInt16"], "System.Byte"),
            Hardware = new HardwareBindingHardware
            {
                ModuleName = "get_low_u16", Kind = "combinational", SemanticId = "candidate.scalar.low-byte",
                ResultWidth = 8, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
            },
            Implementation = new HardwareBindingImplementation { Kind = "candidate" },
            Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1", Target = "portable" },
            Evidence = []
        };
        PrototypeRoslynCandidateResult roslynPrototype = new BoundedRoslynHardwareFrontend(pinnedRoslynInputs)
            .ExtractPrototypeCandidate(roslynRequest, roslynBinding);
        HardwareFrontendResult roslynResult = roslynPrototype.Extraction;
        bool roslynCandidatePassed = roslynPrototype.Status == "CandidateOnly" &&
            roslynPrototype.SourceRevision == "NotEstablished" &&
            roslynPrototype.ProvenanceGaps.Contains("git-commit") &&
            roslynResult.Admission.Verdict == HwAdmissionVerdict.Admitted &&
            roslynResult.CandidateDesign?.Modules.Count == 1;
        if (!roslynCandidatePassed)
            throw new InvalidDataException("Prototype Roslyn candidate did not resolve and lower the exact captured 8080 method: " +
                string.Join(" | ", roslynPrototype.Diagnostics.Select(diagnostic => diagnostic.Code + ": " + diagnostic.Message)));
        FailClosedHardwareIrValidator hwirValidator = new();
        HwValidationResult strict8080 = hwirValidator.Validate(roslynResult.CandidateDesign!);
        if (strict8080.Accepted || !strict8080.Diagnostics.Any(diagnostic => diagnostic.Code == "HWI0301"))
            throw new InvalidDataException("Strict HWIR validation must continue refusing the unestablished Git commit.");
        HwPrototypeValidationResult validated8080 = hwirValidator
            .ValidatePrototypeCandidate(roslynResult.CandidateDesign!);
        if (!validated8080.Accepted || validated8080.Validated is null)
            throw new InvalidDataException("Prototype 8080 HWIR semantic validation refused: " +
                string.Join(" | ", validated8080.Diagnostics.Select(diagnostic => diagnostic.Code + ": " + diagnostic.Message)));
        if (validated8080.Validated.Status != "CandidateOnly" ||
            !validated8080.Validated.ProvenanceGaps.Contains("git-commit"))
            throw new InvalidDataException("Prototype HWIR validation lost its explicit provenance gap.");
        byte[] roslynRequestBytes = JsonSerializer.SerializeToUtf8Bytes(roslynRequest);
        byte[] capturedGetLowBytes = sourceInputRows.Single(row => row.Path == "emu8080.Core/Utils.cs").Bytes;
        PrototypeCandidateBindingV2 prototypeBinding = PrototypeCandidateBindingFactoryV2.Create(
            roslynPrototype, sourceTreeSha256,
            Convert.ToHexStringLower(SHA256.HashData(roslynRequestBytes)),
            typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Name + "/" +
                typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Version,
            capturedGetLowBytes);
        byte[] prototypeBindingBytes = PrototypeCandidateBindingV2Codec.Serialize(prototypeBinding);
        if (PrototypeCandidateBindingV2Codec.Deserialize(prototypeBindingBytes) != prototypeBinding)
            throw new InvalidDataException("Prototype 8080 source/symbol binding did not round-trip canonically.");
        if (prototypeBinding.SourceFileSha256 != sourceInputRows.Single(row => row.Path == "emu8080.Core/Utils.cs").Sha256 ||
            prototypeBinding.RoslynSymbolSha256 != roslynResult.Admission.Symbol?.SymbolDigest)
            throw new InvalidDataException("Prototype binding did not preserve the exact Csc source-byte pin and Roslyn symbol digest.");
        PrototypeCandidateHandoffV2 prototypeHandoff = PrototypeCandidateHandoffV2Codec.Create(
            validated8080.Validated, prototypeBinding);
        byte[] prototypeHandoffBytes = PrototypeCandidateHandoffV2Codec.Serialize(prototypeHandoff);
        var decodedPrototypeHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(prototypeHandoffBytes);
        if (decodedPrototypeHandoff.Handoff != prototypeHandoff ||
            decodedPrototypeHandoff.Candidate.CandidateDesignDigest != prototypeBinding.CandidateDesignDigest ||
            decodedPrototypeHandoff.Binding != prototypeBinding ||
            decodedPrototypeHandoff.Binding.SourceFileSha256 != sourceInputRows.Single(row => row.Path == "emu8080.Core/Utils.cs").Sha256 ||
            decodedPrototypeHandoff.Binding.RoslynSymbolSha256 != roslynResult.Admission.Symbol?.SymbolDigest ||
            decodedPrototypeHandoff.Binding.CanonicalHwirStatus != "NotRun" ||
            decodedPrototypeHandoff.Binding.SourceRevision != "NotEstablished")
            throw new InvalidDataException("Prototype handoff did not retain the exact 8080 candidate/source/Roslyn binding with its non-promotable statuses.");
        string prototypeHandoffSha256 = Convert.ToHexStringLower(SHA256.HashData(prototypeHandoffBytes));
        try
        {
            PrototypeCandidateBindingFactoryV2.Create(roslynPrototype, sourceTreeSha256,
                Convert.ToHexStringLower(SHA256.HashData(roslynRequestBytes)),
                typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Name + "/" +
                    typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Version,
                capturedGetLowBytes.Concat(new byte[] { 0 }).ToArray());
            throw new InvalidDataException("Prototype 8080 binding accepted source bytes changed after Roslyn selection.");
        }
        catch (HwCanonicalException exception) when (exception.Code == "HWI0411") { }
        string hwirSchema = File.ReadAllText(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),
            "schemas", "hwir.v0.1.schema.json")));
        if (!hwirSchema.Contains("^[0-9a-f]{40}$", StringComparison.Ordinal) ||
            Regex.IsMatch(roslynResult.CandidateDesign!.Modules.Single().Origin!.Commit,
                "^[0-9a-f]{40}$", RegexOptions.CultureInvariant))
            throw new InvalidDataException("Canonical HWIR v0.1 source.commit constraint changed or unexpectedly accepts the unestablished commit.");
        string roslynOutcome = "Passed";
        int roslynStageExitCode = 0;
        byte[] roslynResultBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-roslyn-candidate-result/v2",
            candidateOnly = true,
            outcome = roslynOutcome,
            stageExitCode = roslynStageExitCode,
            cscInputsManifestSha256, generatorObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(generatorObservationBytes)),
            requestSha256 = Convert.ToHexStringLower(SHA256.HashData(roslynRequestBytes)),
            sourceRevision = roslynPrototype.SourceRevision, provenanceGaps = roslynPrototype.ProvenanceGaps,
            candidateStatus = roslynPrototype.Status, generatorObservation = "ObservedZeroForThisRun",
            canonicalHwirStatus = "NotRun",
            canonicalHwirReason = "HWIR v0.1 schema requires a 40-hex source commit; source revision is NotEstablished.",
            candidateDesignDigest = validated8080.Validated.CandidateDesignDigest,
            prototypeBinding,
            candidateHandoff = new
            {
                path = "candidate-handoff.json", schema = prototypeHandoff.Schema,
                sha256 = prototypeHandoffSha256, bytes = prototypeHandoffBytes.Length,
                status = "CandidateOnly", canonicalHwirStatus = "NotRun",
                sourceRevision = "NotEstablished"
            },
            roslynResult.Admission.Verdict, roslynResult.Admission.LanguageProfile,
            roslynResult.Admission.TypedBodyDigest,
            symbol = roslynResult.Admission.Symbol is null ? null : new
            {
                roslynResult.Admission.Symbol.Repository, roslynResult.Admission.Symbol.Commit,
                roslynResult.Admission.Symbol.Path, roslynResult.Admission.Symbol.Assembly,
                roslynResult.Admission.Symbol.DeclaringType, roslynResult.Admission.Symbol.Member,
                roslynResult.Admission.Symbol.MemberKind, roslynResult.Admission.Symbol.ParameterTypes,
                roslynResult.Admission.Symbol.ReturnType, roslynResult.Admission.Symbol.GenericArity,
                roslynResult.Admission.Symbol.SourceDigest, roslynResult.Admission.Symbol.SymbolDigest
            },
            candidateModuleCount = roslynResult.CandidateDesign?.Modules.Count ?? 0,
            roslynResult.OwnedBodySourcePaths,
            diagnostics = roslynResult.Admission.Diagnostics.Select(diagnostic => new { diagnostic.Code, diagnostic.Severity, diagnostic.Message })
        });
        PersistArtifact("CW_8080_ROSLYN_REQUEST_DEST", roslynRequestBytes);
        PersistArtifact("CW_8080_ROSLYN_RESULT_DEST", roslynResultBytes);
        PersistArtifact("CW_8080_ROSLYN_HANDOFF_DEST", prototypeHandoffBytes);
        Console.WriteLine("APP_CONTAINER_8080_ROSLYN_RESULT " + Encoding.UTF8.GetString(roslynResultBytes));
        Console.WriteLine("PASS CandidateOnly Roslyn extracted and semantically checked GetLow(ushort) from captured Csc bytes; canonical HWIR remains NotRun because v0.1 requires a pinned commit.");
        Console.WriteLine("APP_CONTAINER_8080_CSC_INPUTS " + JsonSerializer.Serialize(new
        {
            cscInputsManifestSha256, cscCommandSha256, sourceCount = sourceInputRows.Count,
            metadataReferenceCount = metadataInputRows.Count, metadataBytes = metadataInputRows.Sum(row => row.Bytes.Length),
            analyzerCount = analyzerInputRows.Count, additionalFileCount = cscArgv.Skip(1).Count(argument => GetOptionValue(argument, "/additionalfile:") is not null),
            defineCount = cscDefines.Length, defines = cscDefines,
            roslynVerdict = roslynResult.Admission.Verdict, roslynRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(roslynRequestBytes))
        }));
        bool buildPassed = buildRun.Status == "CandidateOnly" && buildRun.ExitCode == 0 && !buildRun.TimedOut &&
            File.Exists(buildLog) && File.Exists(builtAssembly) && buildRun.AppContainerProfileDeleted &&
            buildRun.JobClosed && buildRun.AclsRestored;
        string sourceTreeSha256After = ComputeTreeSha256(sourceSnapshot);
        if (sourceTreeSha256After != sourceTreeSha256)
            throw new InvalidDataException("Frozen external or sandbox 8080 source snapshot changed during the restore/build run.");
        EnsureSnapshotFilesUnchanged(sourceSnapshot, sandboxSource, "at end of run");
        byte[] buildReceipt = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-build-receipt/v1",
            requestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
            requestBytes = buildRequestBytes.Length, requestArtifact = "8080-build-request.json",
            sourceTreeSha256, sourceTreeSha256After,
            buildRun.Status, buildRun.ExitCode, buildRun.Isolation, buildRun.Execution, buildRun.Admission,
            buildRun.AppContainerProfileDeleted, buildRun.JobClosed, buildRun.AclsRestored,
            cscLogSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(buildLog))),
            cscLogArtifact = "8080-build.log",
            cscCommandSha256, cscCommandArtifact = "csc-command-line.txt",
            cscArgvSha256, cscArgvArtifact = "csc-argv.json",
            cscInputsManifestSha256,
            projectAssetsBytes = new FileInfo(projectAssets).Length,
            projectAssetsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets))),
            projectAssetsArtifact = "project.assets.json",
            projectFileSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))),
            projectFileBytes = new FileInfo(projectPath).Length,
            projectFileArtifact = "emu8080.Core.csproj",
            generatorObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(generatorObservationBytes)),
            sdkProjectCaptureRequestSha256 = captureProjectRequestSha256,
            sdkProjectCaptureStatus = sdkProjectCaptureCaptured ? "Captured" : captureProjectRun.ExitCode == 2 ? "Refused" : "NotRun",
            sdkProjectCaptureObservationSha256,
            sdkProjectCaptureSha256, sdkProjectCaptureSchema, sdkProjectCaptureDisposition,
            sdkProjectCaptureSourceCount, cscSourceRows = sourceInputRows.Count, sdkProjectCscSourceSetMatches,
            cscProcessObservation = "NotRun",
            assemblyBytes = File.Exists(builtAssembly) ? new FileInfo(builtAssembly).Length : 0,
            assemblySha256 = File.Exists(builtAssembly) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(builtAssembly))) : null,
            generatedOutputFiles = generatedFiles.Length,
            generatedOutputBytes = generatedRows.Sum(row => row.bytes),
            generatedOutputManifestSha256 = generatedManifestSha256,
            activeProcessLimit = 4, jobMemoryLimitBytes = 1536L << 20,
            buildPassed
        });
        PersistArtifact("CW_8080_BUILD_RECEIPT_DEST", buildReceipt);
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build-receipt.json"), buildReceipt);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "generator-observation.json"), generatorObservationBytes);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "roslyn-result.json"), roslynResultBytes);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "candidate-handoff.json"), prototypeHandoffBytes);
        }
        if (!buildPassed)
        {
            string tail = File.Exists(buildLog) ? string.Join(Environment.NewLine, File.ReadLines(buildLog).TakeLast(60)) : "<no diagnostic build log>";
            Console.WriteLine("APP_CONTAINER_8080_BUILD_NOT_PASSED " + Encoding.UTF8.GetString(buildReceipt));
            Console.WriteLine(tail);
        }
        else
        {
            Console.WriteLine("PASS 8080 dotnet build ran inside the bounded capability-free AppContainer process tree; exact Csc log and assembly captured.");
            Console.WriteLine("APP_CONTAINER_8080_BUILD_RESULT " + Encoding.UTF8.GetString(buildReceipt));
        }
        byte[] requestReceipt = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-offline-restore-receipt/v1",
            requestSha256, sourceTreeSha256, sourceTreeSha256After, packageInputSha256,
            feedPackageSha256, assetsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets))),
            assetsBytes = new FileInfo(projectAssets).Length,
            restoredPackageSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(restoredPackage))),
            projectRestoreRun.Status, projectRestoreRun.ExitCode, projectRestoreRun.Isolation,
            projectRestoreRun.Execution, projectRestoreRun.Admission,
            projectRestoreRun.AppContainerProfileDeleted, projectRestoreRun.JobClosed, projectRestoreRun.AclsRestored,
            stagedSdk.ManifestSha256, stagedSdk.FileCount, stagedSdk.TotalBytes,
            closureCompleteness = stagedSdk.ClosureCompleteness, provenance = stagedSdk.Provenance
        });
        PersistArtifact("CW_8080_RESTORE_RECEIPT_DEST", requestReceipt);
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-restore-receipt.json"), requestReceipt);
            byte[] runManifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-captured-run/v4",
                runId = Path.GetFileName(runArtifactsDirectory),
                restoreRequest = new
                {
                    path = "8080-restore-request.json", sha256 = requestSha256, bytes = receiptRequest.Length,
                    configPath = "8080-NuGet.Config",
                    configSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(offlineConfig))),
                    projectPath = "emu8080.Core.csproj",
                    projectSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath)))
                },
                restoreReceipt = new { path = "8080-restore-receipt.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(requestReceipt)) },
                buildRequest = new
                {
                    path = "8080-build-request.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
                    bytes = buildRequestBytes.Length
                },
                projectAssets = new
                {
                    path = "project.assets.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets))),
                    bytes = new FileInfo(projectAssets).Length
                },
                project = new
                {
                    path = "emu8080.Core.csproj", sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))),
                    bytes = new FileInfo(projectPath).Length
                },
                sdkProjectCaptureObservation = new
                {
                    path = "sdk-project-capture-observation.json", sha256 = sdkProjectCaptureObservationSha256,
                    bytes = sdkProjectCaptureObservationBytes.Length,
                    status = sdkProjectCaptureCaptured ? "Captured" : captureProjectRun.ExitCode == 2 ? "Refused" : "NotRun"
                },
                sdkProjectCaptureRequest = new
                {
                    path = "8080-sdk-project-capture-request.json", sha256 = captureProjectRequestSha256,
                    bytes = captureProjectRequestBytes.Length
                },
                sdkProjectCapture = sdkProjectCaptureCaptured ? new
                {
                    path = "sdk-project-capture.json", sha256 = sdkProjectCaptureSha256,
                    bytes = sdkProjectCaptureBytes!.Length, schema = sdkProjectCaptureSchema,
                    status = sdkProjectCaptureDisposition, sourceCount = sdkProjectCaptureSourceCount,
                    cscSourceSetMatches = sdkProjectCscSourceSetMatches
                } : null,
                buildLog = new { path = "8080-build.log", sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(buildLog))), bytes = new FileInfo(buildLog).Length },
                cscCommand = new { path = "csc-command-line.txt", sha256 = cscCommandSha256, bytes = cscCommandBytes.Length },
                cscArgv = new { path = "csc-argv.json", sha256 = cscArgvSha256, bytes = cscArgvBytes.Length, argumentCount = cscArgv.Length },
                cscInputs = new { path = "csc-inputs/csc-input-capture.json", sha256 = cscInputsManifestSha256 },
                generatorObservation = new { path = "generator-observation.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(generatorObservationBytes)) },
                buildReceipt = new { path = "8080-build-receipt.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(buildReceipt)) },
                roslynResult = new { path = "roslyn-result.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(roslynResultBytes)) },
                candidateHandoff = new
                {
                    path = "candidate-handoff.json", sha256 = prototypeHandoffSha256,
                    bytes = prototypeHandoffBytes.Length, status = "CandidateOnly",
                    canonicalHwirStatus = "NotRun", sourceRevision = "NotEstablished"
                }
            });
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "run-manifest.json"), runManifest);
        }
        string receiptPath = Path.Combine(output, "8080-offline-restore-receipt.json");
        File.WriteAllBytes(receiptPath, requestReceipt);
        string receiptSha256 = Convert.ToHexStringLower(SHA256.HashData(requestReceipt));
        Console.WriteLine("PASS 8080 net11.0 restore completed from the frozen local feed inside the capability-free AppContainer; external source snapshot unchanged.");
        Console.WriteLine("APP_CONTAINER_8080_OFFLINE_RESTORE_RESULT " + Encoding.UTF8.GetString(requestReceipt));
        Console.WriteLine("APP_CONTAINER_8080_OFFLINE_RESTORE_RECEIPT " + receiptPath + " " + receiptSha256);
    }
    }
    else
    {
        Console.WriteLine("SKIP synthetic offline restore: current AppContainer profile does not expose a usable NuGet known-folder path; set CW_RUN_SYNTHETIC_OFFLINE_RESTORE=1 to retry.");
    }
    string compilerDirectory = Path.Combine(tools, "roslyn");
    CopyDirectory(Path.Combine(sdk, "Roslyn", "bincore"), compilerDirectory);
    string refPack = Directory.GetDirectories(Path.Combine(systemDotnet, "packs", "Microsoft.NETCore.App.Ref"))
        .OrderByDescending(path => Version.TryParse(Path.GetFileName(path), out Version? version) ? version : new Version(0, 0))
        .Select(path => Path.Combine(path, "ref", "net" + Environment.Version.Major + ".0"))
        .First(Directory.Exists);
    string inputs = Path.Combine(root, "csc-inputs");
    string references = Path.Combine(inputs, "references");
    string workspace = Path.Combine(root, "csc-workspace");
    Directory.CreateDirectory(references);
    Directory.CreateDirectory(workspace);
    foreach (string name in new[] { "System.Runtime.dll", "System.Console.dll" })
        File.Copy(Path.Combine(refPack, name), Path.Combine(references, name));
    string cscSource = Path.Combine(inputs, "Probe.cs");
    File.WriteAllText(cscSource, "public static class Probe { public static int Add(int a, int b) => a + b; }", new UTF8Encoding(false));
    string cscOutput = Path.Combine(output, "AppContainer.Csc.Probe.dll");
    string response = Path.Combine(workspace, "csc.rsp");
    File.WriteAllLines(response,
    [
        "/noconfig", "/nostdlib+", "/target:library", "/deterministic+",
        "/out:\"" + cscOutput + "\"",
        "/reference:\"" + Path.Combine(references, "System.Runtime.dll") + "\"",
        "/reference:\"" + Path.Combine(references, "System.Console.dll") + "\"",
        "\"" + cscSource + "\""
    ], new UTF8Encoding(false));
    var cscRequest = new WindowsAppContainerProcessHostV1.Request(lease,
        Path.Combine(compilerDirectory, "csc.exe"), ["@" + response], workspace,
        ImmutableDictionary<string, string>.Empty
            .Add("DOTNET_ROOT", tools).Add("DOTNET_ROOT_X64", tools)
            .Add("DOTNET_MULTILEVEL_LOOKUP", "0").Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1"),
        [new(tools), new(inputs), new(workspace)],
        [new(output), new(temp), new(localAppData), new(userProfile)], 60, 1024L << 20);
    WindowsAppContainerProcessHostV1.Result cscRun = WindowsAppContainerProcessHostV1.Run(cscRequest);
    if (cscRun.Status != "CandidateOnly" || cscRun.ExitCode != 0 || cscRun.TimedOut || !File.Exists(cscOutput) ||
        !cscRun.AppContainerProfileDeleted || !cscRun.JobClosed || !cscRun.AclsRestored)
        throw new InvalidOperationException("Staged Csc AppContainer probe failed: " + string.Join(" | ", cscRun.Diagnostics) +
            " | result=" + JsonSerializer.Serialize(cscRun));
    Console.WriteLine("PASS staged .NET SDK Roslyn csc.exe compiled a synthetic source inside capability-free AppContainer.");
    Console.WriteLine("APP_CONTAINER_CSC_RESULT " + JsonSerializer.Serialize(new
    {
        cscRun.Status, cscRun.ExitCode, cscRun.Isolation, cscRun.Execution, cscRun.Admission,
        cscSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(compilerDirectory, "csc.exe")))),
        outputBytes = new FileInfo(cscOutput).Length,
        outputSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cscOutput)))
    }));

    string exactCscOutput = Path.Combine(output, "FileGrantProbe.dll");
    File.WriteAllBytes(exactCscOutput, []);
    string exactCscOriginalSddl = GetFileAclSddl(exactCscOutput);
    string exactCscResponse = Path.Combine(workspace, "csc-file-grant.rsp");
    File.WriteAllLines(exactCscResponse,
    [
        "/noconfig", "/nostdlib+", "/target:library", "/deterministic+", "/debug-",
        "/out:\"" + exactCscOutput + "\"",
        "/reference:\"" + Path.Combine(references, "System.Runtime.dll") + "\"",
        "/reference:\"" + Path.Combine(references, "System.Console.dll") + "\"",
        "\"" + cscSource + "\""
    ], new UTF8Encoding(false));
    var exactCscRequest = new WindowsAppContainerProcessHostV1.Request(lease,
        Path.Combine(compilerDirectory, "csc.exe"), ["@" + exactCscResponse], workspace,
        ImmutableDictionary<string, string>.Empty
            .Add("DOTNET_ROOT", tools).Add("DOTNET_ROOT_X64", tools)
            .Add("DOTNET_MULTILEVEL_LOOKUP", "0").Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1"),
        [new(tools), new(inputs), new(workspace), new(app)],
        [new(output), new(temp), new(localAppData), new(userProfile)], 60, 1024L << 20)
    {
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    };
    WindowsAppContainerProcessHostV1.Result exactCscRun = WindowsAppContainerProcessHostV1.Run(exactCscRequest);
    if (exactCscRun.Status != "CandidateOnly" || exactCscRun.ExitCode != 0 || exactCscRun.TimedOut ||
        !exactCscRun.AppContainerProfileDeleted || !exactCscRun.JobClosed || !exactCscRun.AclsRestored ||
        new FileInfo(exactCscOutput).Length == 0 || GetFileAclSddl(exactCscOutput) != exactCscOriginalSddl)
        throw new InvalidOperationException("Csc output-directory grant failed or ACL changed: " +
            string.Join(" | ", exactCscRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(exactCscRun));
    Console.WriteLine("PASS staged Csc emitted PE inside a declared output directory.");
    Console.WriteLine("APP_CONTAINER_CSC_FILE_GRANT_RESULT " + JsonSerializer.Serialize(new
    {
        exactCscRun.Status, exactCscRun.ExitCode, exactCscRun.Isolation, exactCscRun.Execution, exactCscRun.Admission,
        cscSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(compilerDirectory, "csc.exe")))),
        outputBytes = new FileInfo(exactCscOutput).Length,
        outputSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(exactCscOutput))),
        aclRestored = GetFileAclSddl(exactCscOutput) == exactCscOriginalSddl
    }));

    string aliasTarget = Path.Combine(app, "cwd-alias-project");
    Directory.CreateDirectory(aliasTarget);
    string aliasPolicyResult = Path.Combine(output, "external-alias-policy.json");
    string tempRootAclBeforeAliases = GetDirectoryAclSddl(Path.GetTempPath());
    string aliasPolicyPath = Path.Combine(Path.GetTempPath(), "cw-external-cwd-policy-" + Guid.NewGuid().ToString("N"), "project");
    Directory.CreateDirectory(Path.GetDirectoryName(aliasPolicyPath)!);
    listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    port = ((IPEndPoint)listener.LocalEndpoint).Port;
    var aliasPolicyRequest = Request(lease, "appcontainer-alias-probe", assembly,
        aliasPolicyResult, outside, port, tools, app, output, temp, localAppData, userProfile) with
    {
        WorkingDirectory = aliasPolicyPath,
        ExternalWorkingDirectoryAlias = new(aliasPolicyPath, "app/cwd-alias-project"),
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    };
    WindowsAppContainerProcessHostV1.Result aliasPolicyRun;
    try { aliasPolicyRun = WindowsAppContainerProcessHostV1.Run(aliasPolicyRequest); }
    finally { CleanupExternalAliasParent(aliasPolicyPath, aliasTarget); }
    if (GetDirectoryAclSddl(Path.GetTempPath()) != tempRootAclBeforeAliases)
        throw new InvalidOperationException("External alias policy changed the global TEMP DACL.");
    if (aliasPolicyRun.Status != "CandidateOnly" || aliasPolicyRun.ExitCode != 0 || aliasPolicyRun.TimedOut ||
        !aliasPolicyRun.ExternalWorkingDirectoryAliasRemoved || !aliasPolicyRun.AclsRestored || Directory.Exists(aliasPolicyPath))
        throw new InvalidOperationException("External alias denial probe failed or left ACL/junction state: " +
            string.Join(" | ", aliasPolicyRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(aliasPolicyRun));
    using (JsonDocument aliasPolicy = JsonDocument.Parse(File.ReadAllBytes(aliasPolicyResult)))
    {
        JsonElement policy = aliasPolicy.RootElement;
        if (!Path.GetFullPath(policy.GetProperty("cwd").GetString()!).Equals(aliasPolicyPath, StringComparison.OrdinalIgnoreCase) ||
            !policy.GetProperty("outsideReadDenied").GetBoolean() ||
            !policy.GetProperty("outsideWriteDenied").GetBoolean() ||
            !policy.GetProperty("loopbackDenied").GetBoolean() ||
            !SHA256.HashData(outsideBefore).SequenceEqual(SHA256.HashData(File.ReadAllBytes(outside))))
            throw new InvalidOperationException("External alias did not preserve outside-TEMP/network denial: " + policy);
    }
    Console.WriteLine("PASS external alias AppContainer retained outside-TEMP read/write and network denial; alias removed.");

    string aliasTimeoutParent = Path.Combine(Path.GetTempPath(), "cw-external-cwd-timeout-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(aliasTimeoutParent);
    string aliasTimeoutPath = Path.Combine(aliasTimeoutParent, "project");
    WindowsAppContainerProcessHostV1.Result aliasTimeoutRun;
    try
    {
        aliasTimeoutRun = WindowsAppContainerProcessHostV1.Run(
            Request(lease, "appcontainer-sleep-probe", assembly, Path.Combine(output, "alias-timeout-probe.json"),
                outside, port, tools, app, output, temp, localAppData, userProfile) with
            {
                WorkingDirectory = aliasTimeoutPath,
                TimeoutSeconds = 2,
                DirectoryJunctions = [new("app/authorized-output-junction", "output")],
                ExternalWorkingDirectoryAlias = new(aliasTimeoutPath, "app/cwd-alias-project")
            });
    }
    finally { CleanupExternalAliasParent(aliasTimeoutPath, aliasTarget); }
    if (GetDirectoryAclSddl(Path.GetTempPath()) != tempRootAclBeforeAliases)
        throw new InvalidOperationException("External alias timeout changed the global TEMP DACL.");
    if (!aliasTimeoutRun.TimedOut || aliasTimeoutRun.Status != "Refused" || !aliasTimeoutRun.JobClosed ||
        !aliasTimeoutRun.AppContainerProfileDeleted || !aliasTimeoutRun.AclsRestored ||
        !aliasTimeoutRun.ExternalWorkingDirectoryAliasRemoved || Directory.Exists(aliasTimeoutPath))
        throw new InvalidOperationException("External alias timeout did not terminate and clean up host state: " +
            string.Join(" | ", aliasTimeoutRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(aliasTimeoutRun));
    Console.WriteLine("PASS external CWD alias timeout terminated the job, removed the junction, and restored ACLs.");

    string sleepMarker = Path.Combine(output, "sleep-probe.json");
    var timeout = WindowsAppContainerProcessHostV1.Run(Request(lease, "appcontainer-sleep-probe", assembly,
        sleepMarker, outside, port, tools, app, output, temp, localAppData, userProfile) with
    {
        TimeoutSeconds = 2,
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    });
    if (!timeout.TimedOut || timeout.Status != "Refused" || !timeout.JobClosed ||
        !timeout.AppContainerProfileDeleted || !timeout.AclsRestored)
        throw new InvalidOperationException("AppContainer timeout or cleanup failed: " + string.Join(" | ", timeout.Diagnostics));
    Console.WriteLine("PASS AppContainer timeout terminates the job and restores profile/ACLs.");

    using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
    var cancelled = WindowsAppContainerProcessHostV1.Run(Request(lease, "appcontainer-sleep-probe", assembly,
        Path.Combine(output, "cancel-probe.json"), outside, port, tools, app, output, temp, localAppData, userProfile)
        with
        {
            CancellationToken = cancellation.Token,
            DirectoryJunctions = [new("app/authorized-output-junction", "output")]
        });
    if (cancelled.TimedOut || cancelled.Status != "Refused" || cancelled.JobClosed != true ||
        !cancelled.AppContainerProfileDeleted || !cancelled.AclsRestored ||
        cancelled.Diagnostics.All(message => !message.Contains("was cancelled", StringComparison.Ordinal)))
        throw new InvalidOperationException("AppContainer cancellation or cleanup failed: " + string.Join(" | ", cancelled.Diagnostics));
    Console.WriteLine("PASS AppContainer cancellation terminates the job and restores profile/ACLs.");
    return 0;
}
finally
{
    try { listener?.Stop(); } catch { }
    if (outputJunction is not null && Directory.Exists(outputJunction) &&
        (File.GetAttributes(outputJunction) & FileAttributes.ReparsePoint) != 0)
        Directory.Delete(outputJunction, recursive: false);
    try { lease.Close(); } catch { }
    if (Directory.Exists(root) && IsOrdinaryTree(root)) Directory.Delete(root, recursive: true);
    if (File.Exists(outside)) File.Delete(outside);
}

static WindowsAppContainerProcessHostV1.Request Request(WindowsAppContainerProcessHostV1.SandboxLease lease,
    string mode, string assembly, string result, string outside, int port, string tools, string app, string output, string temp, string localAppData, string userProfile) => new(
        lease,
        Path.Combine(app, "CircuitWeave.WindowsAppContainerHost.Tests.exe"),
        [mode, result, outside, port.ToString(System.Globalization.CultureInfo.InvariantCulture)],
        app,
        ImmutableDictionary<string, string>.Empty
            .Add("CW_PROBE_RESULT", result)
            .Add("DOTNET_ROOT", tools)
            .Add("DOTNET_ROOT_X64", tools)
            .Add("DOTNET_MULTILEVEL_LOOKUP", "0")
        .Add("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
        .Add("USERPROFILE", userProfile)
        .Add("APPDATA", userProfile)
        .Add("LOCALAPPDATA", localAppData),
        [new(tools), new(app)], [new(output), new(temp), new(localAppData), new(userProfile)], 30, 512L << 20);

static string GetFileAclSddl(string path) => new FileInfo(path).GetAccessControl(AccessControlSections.Access)
    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);

static string GetDirectoryAclSddl(string path) => new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
    .GetSecurityDescriptorSddlForm(AccessControlSections.Access);

static bool HasPrivateSandboxAcl(string path, string expectedOwnerSid)
{
    DirectorySecurity security = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner);
    SecurityIdentifier expectedOwner = new(expectedOwnerSid);
    SecurityIdentifier system = new(WellKnownSidType.LocalSystemSid, null);
    AuthorizationRuleCollection rules = security.GetAccessRules(includeExplicit: true, includeInherited: true,
        targetType: typeof(SecurityIdentifier));
    var actual = rules.Cast<FileSystemAccessRule>().ToArray();
    return security.AreAccessRulesProtected && security.GetOwner(typeof(SecurityIdentifier)).Equals(expectedOwner) &&
        actual.Length == 2 && actual.All(rule => rule.AccessControlType == AccessControlType.Allow &&
            rule.FileSystemRights == FileSystemRights.FullControl &&
            rule.InheritanceFlags == (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit) &&
            rule.PropagationFlags == PropagationFlags.None) &&
        actual.Any(rule => rule.IdentityReference.Equals(expectedOwner)) &&
        actual.Any(rule => rule.IdentityReference.Equals(system));
}

static void CleanupExternalAliasParent(string aliasPath, string expectedTarget)
{
    string alias = Path.GetFullPath(aliasPath);
    string target = Path.GetFullPath(expectedTarget);
    string parent = Path.GetDirectoryName(alias) ?? throw new InvalidDataException("Alias path has no parent.");
    if (File.Exists(alias) || Directory.Exists(alias))
    {
        FileAttributes attributes = File.GetAttributes(alias);
        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            string? actualTarget = new DirectoryInfo(alias).ResolveLinkTarget(true)?.FullName;
            if (actualTarget is null || !Path.GetFullPath(actualTarget).Equals(target, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("External alias cleanup refused an unexpected junction target.");
            Directory.Delete(alias, recursive: false);
        }
        else
        {
            if (Directory.EnumerateFileSystemEntries(alias).Any())
                throw new InvalidDataException("External alias cleanup refused a nonempty ordinary directory.");
            Directory.Delete(alias, recursive: false);
        }
    }
    if (Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
        Directory.Delete(parent, recursive: false);
}

static int ExactFileGrantPolicyProbe()
{
    if (!OperatingSystem.IsWindows()) return 0;
    WindowsAppContainerProcessHostV1.SandboxLease lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
    try
    {
        string read = Path.Combine(lease.Path, "read");
        string write = Path.Combine(lease.Path, "write");
        string temp = Path.Combine(lease.Path, "temp");
        string local = Path.Combine(lease.Path, "local-app-data");
        string profile = Path.Combine(lease.Path, "user-profile");
        Directory.CreateDirectory(read);
        Directory.CreateDirectory(write);
        Directory.CreateDirectory(temp);
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(profile);
        string target = Path.Combine(read, "existing-output.bin");
        string childMarker = Path.Combine(write, "child-was-not-launched.txt");
        byte[] before = Encoding.ASCII.GetBytes("unchanged");
        File.WriteAllBytes(target, before);
        string acl = GetFileAclSddl(target);
        string currentExecutable = Environment.ProcessPath ??
            throw new InvalidOperationException("Current test executable path is unavailable.");
        string application = Path.Combine(read, Path.GetFileName(currentExecutable));
        File.Copy(currentExecutable, application);
        var request = new WindowsAppContainerProcessHostV1.Request(lease,
            application, [], read, ImmutableDictionary<string, string>.Empty,
            [new(read)], [new(write), new(temp), new(local), new(profile)],
            5, 256L << 20)
        {
            FileWriteGrants = [new(target)]
        };
        WindowsAppContainerProcessHostV1.Result result = WindowsAppContainerProcessHostV1.Run(request);
        if (result.Status != "Refused" || result.ExitCode is not null || result.TimedOut ||
            result.Diagnostics.All(message => !message.Contains("same-user process can create a hard-link alias", StringComparison.Ordinal)) ||
            !before.SequenceEqual(File.ReadAllBytes(target)) || GetFileAclSddl(target) != acl || File.Exists(childMarker))
            throw new InvalidOperationException("Unsafe exact-file grant was not refused before process creation: " +
                JsonSerializer.Serialize(result));
        Console.WriteLine("PASS exact-file grant fail-closed policy: no child launch, ACL change, or target-byte change.");
        Console.WriteLine(JsonSerializer.Serialize(result));
        return 0;
    }
    finally { lease.Close(); }
}

static int Probe(string mode, string[] probeArgs)
{
    if (mode == "appcontainer-root-anchor-probe")
    {
        if (probeArgs.Length != 4) return 64;
        string root = probeArgs[0];
        string rootProbeResultPath = probeArgs[1];
        string boundaryOutsideProbePath = probeArgs[2];
        string outputJunction = probeArgs[3];
        bool attributesReadable = (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0;
        bool directoryListingDenied = false;
        try { _ = Directory.GetFileSystemEntries(root); }
        catch (UnauthorizedAccessException) { directoryListingDenied = true; }
        catch (IOException) { directoryListingDenied = true; }
        bool boundaryAccepted = false, boundaryEscapeDenied = false, boundaryReparseDenied = false;
        using (AppContainerPathBoundaryV1.BeginCaptureScope())
        {
            boundaryAccepted = true;
            try { AppContainerPathBoundaryV1.EnsureNoReparse(boundaryOutsideProbePath, "Sandbox boundary probe"); }
            catch (InvalidDataException ex) when (ex.Message.Contains("escaped the host-issued", StringComparison.Ordinal))
            { boundaryEscapeDenied = true; }
            try
            {
                AppContainerPathBoundaryV1.EnsureNoReparse(
                    Path.Combine(outputJunction, Path.GetFileName(rootProbeResultPath)), "Sandbox boundary probe");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("Reparse point", StringComparison.Ordinal))
            { boundaryReparseDenied = true; }
        }
        File.WriteAllText(rootProbeResultPath, JsonSerializer.Serialize(new
        {
            attributesReadable, directoryListingDenied, boundaryAccepted, boundaryEscapeDenied, boundaryReparseDenied
        }));
        return attributesReadable && directoryListingDenied && boundaryAccepted && boundaryEscapeDenied && boundaryReparseDenied ? 0 : 42;
    }
    if (probeArgs.Length != 3)
    {
        File.WriteAllText(Environment.GetEnvironmentVariable("CW_PROBE_RESULT")!, JsonSerializer.Serialize(new { args = probeArgs }));
        return 64;
    }
    string resultPath = probeArgs[0];
    string outsidePath = probeArgs[1];
    int port = int.Parse(probeArgs[2], System.Globalization.CultureInfo.InvariantCulture);
    if (mode == "appcontainer-sleep-probe")
    {
        File.WriteAllText(resultPath, JsonSerializer.Serialize(new { processId = Environment.ProcessId }));
        Thread.Sleep(TimeSpan.FromMinutes(5));
        return 0;
    }
    if (mode is "appcontainer-file-write-probe" or "appcontainer-file-write-fail-probe")
    {
        bool exactFileWriteSucceeded = false;
        bool neighborWriteDenied = false;
        string? diagnostic = null;
        try
        {
            File.WriteAllText(outsidePath, "overwritten by exact file grant", Encoding.ASCII);
            exactFileWriteSucceeded = true;
        }
        catch (Exception ex) { diagnostic = ex.GetType().Name + ":" + ex.Message; }
        try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(outsidePath)!, "neighboring-read-only.txt"), "unauthorized neighbor write"); }
        catch (UnauthorizedAccessException) { neighborWriteDenied = true; }
        catch (IOException) { neighborWriteDenied = true; }
        File.WriteAllText(resultPath, JsonSerializer.Serialize(new { exactFileWriteSucceeded, neighborWriteDenied, diagnostic }));
        return mode == "appcontainer-file-write-fail-probe" ? 23 : 0;
    }
    if (mode == "appcontainer-alias-probe")
    {
        bool aliasOutsideReadDenied = false, aliasOutsideWriteDenied = false, aliasLoopbackDenied;
        try { _ = File.ReadAllBytes(outsidePath); }
        catch (UnauthorizedAccessException) { aliasOutsideReadDenied = true; }
        catch (IOException) { aliasOutsideReadDenied = true; }
        try { File.WriteAllText(outsidePath, "unauthorized alias write"); }
        catch (UnauthorizedAccessException) { aliasOutsideWriteDenied = true; }
        catch (IOException) { aliasOutsideWriteDenied = true; }
        aliasLoopbackDenied = IsLoopbackDenied(port);
        File.WriteAllText(resultPath, JsonSerializer.Serialize(new
        {
            cwd = Environment.CurrentDirectory, outsideReadDenied = aliasOutsideReadDenied,
            outsideWriteDenied = aliasOutsideWriteDenied, loopbackDenied = aliasLoopbackDenied
        }));
        return 0;
    }
    bool insideWriteSucceeded = false;
    try
    {
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(resultPath)!, "inside-write.txt"), "allowed");
        insideWriteSucceeded = true;
    }
    catch { }
    bool insideJunctionWriteSucceeded = false;
    try
    {
        string junction = Environment.GetEnvironmentVariable("CW_PROBE_JUNCTION_OUTPUT")!;
        File.WriteAllText(Path.Combine(junction, "junction-write.txt"), "allowed-through-exact-grant");
        insideJunctionWriteSucceeded = true;
    }
    catch { }
    bool outsideWriteDenied = false;
    try { File.WriteAllText(outsidePath, "unauthorized"); }
    catch (UnauthorizedAccessException) { outsideWriteDenied = true; }
    catch (IOException) { outsideWriteDenied = true; }
    bool outsideReadDenied = false;
    try { _ = File.ReadAllBytes(outsidePath); }
    catch (UnauthorizedAccessException) { outsideReadDenied = true; }
    catch (IOException) { outsideReadDenied = true; }
    bool loopbackDenied;
    string networkDiagnostic;
    try
    {
        loopbackDenied = IsLoopbackDenied(port);
        networkDiagnostic = loopbackDenied ? "connection refused or timed out within 3 seconds" : "connected";
    }
    catch (Exception ex)
    {
        loopbackDenied = false;
        networkDiagnostic = ex.GetType().Name + ":" + ex.Message;
    }
    File.WriteAllText(resultPath, JsonSerializer.Serialize(new
    {
        insideWriteSucceeded,
        insideJunctionWriteSucceeded,
        outsideWriteDenied,
        outsideReadDenied,
        loopbackDenied,
        networkDiagnostic,
        processId = Environment.ProcessId,
        nugetEnvironment = new
        {
            appData = Environment.GetEnvironmentVariable("APPDATA"),
            localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA"),
            userProfile = Environment.GetEnvironmentVariable("USERPROFILE"),
            programFilesX86 = Environment.GetEnvironmentVariable("PROGRAMFILES(X86)")
        }
    }));
    return 0;
}

static bool IsLoopbackDenied(int port)
{
    using var client = new TcpClient();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    try
    {
        client.ConnectAsync(IPAddress.Loopback, port, timeout.Token).AsTask().GetAwaiter().GetResult();
        return false;
    }
    catch (OperationCanceledException) { return true; }
    catch (Exception ex) when (ex is SocketException or IOException) { return true; }
}
static void CopyDirectory(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (string file in Directory.EnumerateFiles(source))
        File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
    foreach (string directory in Directory.EnumerateDirectories(source))
        CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
}

static string ComputeTreeSha256(string root)
{
    string fullRoot = Path.GetFullPath(root);
    if (!Directory.Exists(fullRoot)) throw new DirectoryNotFoundException("Input tree is missing: " + fullRoot);
    var rows = Directory.EnumerateFiles(fullRoot, "*", SearchOption.AllDirectories)
        .Select(path => new
        {
            path = Path.GetRelativePath(fullRoot, path).Replace('\\', '/'),
            bytes = new FileInfo(path).Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))
        })
        .OrderBy(row => row.path, StringComparer.OrdinalIgnoreCase)
        .ToArray();
    return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows)));
}

static void EnsureSnapshotFilesUnchanged(string frozenSnapshot, string buildCopy, string checkpoint)
{
    string snapshotRoot = Path.GetFullPath(frozenSnapshot);
    string buildRoot = Path.GetFullPath(buildCopy);
    foreach (string sourcePath in Directory.EnumerateFiles(snapshotRoot, "*", SearchOption.AllDirectories))
    {
        string relative = Path.GetRelativePath(snapshotRoot, sourcePath);
        string copyPath = Path.Combine(buildRoot, relative);
        if (!File.Exists(copyPath))
            throw new InvalidDataException($"Frozen input disappeared from the isolated build copy {checkpoint}: {relative}");
        FileInfo source = new(sourcePath);
        FileInfo copy = new(copyPath);
        if (source.Length != copy.Length ||
            !SHA256.HashData(File.ReadAllBytes(sourcePath)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(copyPath))))
            throw new InvalidDataException($"Frozen input bytes changed in the isolated build copy {checkpoint}: {relative}");
    }
}

static bool IsPathUnder(string path, string root)
{
    string fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    string fullPath = Path.GetFullPath(path);
    string relative = Path.GetRelativePath(fullRoot, fullPath);
    return !Path.IsPathRooted(relative) && relative != ".." &&
        !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}

static void PersistArtifact(string destinationEnvironmentVariable, byte[] bytes)
{
    string? configured = Environment.GetEnvironmentVariable(destinationEnvironmentVariable);
    if (string.IsNullOrWhiteSpace(configured)) return;
    string? runDirectory = Environment.GetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR");
    if (destinationEnvironmentVariable.StartsWith("CW_8080_", StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(runDirectory))
        configured = Path.Combine(runDirectory, Path.GetFileName(configured));
    PersistArtifactTo(configured, bytes);
}

static string? Get8080DirectoryDestination(string environmentVariable, string runDirectoryName)
{
    string? runDirectory = Environment.GetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR");
    if (!string.IsNullOrWhiteSpace(runDirectory))
        return Path.Combine(runDirectory, runDirectoryName);
    return Environment.GetEnvironmentVariable(environmentVariable);
}

static string? GetOptionValue(string argument, string optionPrefix)
{
    string dashPrefix = "-" + optionPrefix[1..];
    if (argument.StartsWith(optionPrefix, StringComparison.OrdinalIgnoreCase))
        return argument[optionPrefix.Length..];
    if (argument.StartsWith(dashPrefix, StringComparison.OrdinalIgnoreCase))
        return argument[dashPrefix.Length..];
    return null;
}

static void PersistArtifactTo(string configured, byte[] bytes)
{
    string artifactsRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "artifacts"));
    string destination = Path.GetFullPath(configured);
    string relative = Path.GetRelativePath(artifactsRoot, destination);
    if (relative == "." || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
        Path.IsPathRooted(relative))
        throw new InvalidDataException("Artifact destination must be inside the repository artifacts directory.");
    string parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Artifact destination has no parent directory.");
    Directory.CreateDirectory(parent);
    if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR")) &&
        IsPathUnder(destination, Environment.GetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR")!))
    {
        using FileStream stream = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }
    else
        File.WriteAllBytes(destination, bytes);
}

static bool IsOrdinaryTree(string root)
{
    if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) return false;
    foreach (string item in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
        if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) return false;
    return true;
}

static void CreateJunction(string link, string target)
{
    var start = new ProcessStartInfo("cmd.exe")
    {
        Arguments = "/d /c mklink /J \"" + link + "\" \"" + target + "\"",
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };
    using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start cmd.exe to create a test junction.");
    string stdout = process.StandardOutput.ReadToEnd();
    string stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0 || (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
        throw new InvalidOperationException("Could not create test junction: " + stdout + stderr);
}

static class Native
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
        SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int argumentCount);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    internal static string[] CommandLineToArgv(string commandLine)
    {
        IntPtr argv = CommandLineToArgvW(commandLine, out int count);
        if (argv == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(),
                "CommandLineToArgvW failed to tokenize the captured Csc command line.");
        try
        {
            string[] values = new string[count];
            for (int index = 0; index < count; index++)
            {
                IntPtr value = System.Runtime.InteropServices.Marshal.ReadIntPtr(argv, index * IntPtr.Size);
                values[index] = System.Runtime.InteropServices.Marshal.PtrToStringUni(value)
                    ?? throw new InvalidDataException("CommandLineToArgvW returned a null argument.");
            }
            return values;
        }
        finally { _ = LocalFree(argv); }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
        SetLastError = true, ExactSpelling = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool CreateHardLinkW(string fileName, string existingFileName, IntPtr securityAttributes);
}

