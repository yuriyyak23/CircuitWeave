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
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CircuitWeave.Bindings;
using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.HWIR;
using CircuitWeave.WindowsAppContainerHost.Tests;

if (args.Length == 1 && args[0] == "windows-csc-generator-attestation-v1-fixture")
    return WindowsCscGeneratorObservationAttestationV1Fixtures.Run();

if (args.Length == 1 && args[0] == "windows-csc-generator-attestation-v2-fixture")
    return WindowsCscGeneratorObservationAttestationV2Fixtures.Run();

if (args.Length == 3 && args[0] == "csc-analyzer-timing-diagnostic-v1-fixture")
    return CscAnalyzerTimingDiagnosticV1Fixtures.Run(args[1], args[2]);

if (args.Length == 1 && args[0] == "exact-file-grant-policy-probe")
    return ExactFileGrantPolicyProbe();

if ((args.Length is 5 or 7) && args[0] == "msbuild-import-observer-probe")
    return MsBuildImportObservationProbe.Run(args[1..]);

if (args.Length == 3 && args[0] == "csc-analyzer-crosswalk-fixture")
{
    using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(args[1]));
    JsonElement rows = manifest.RootElement.GetProperty("analyzers");
    CscAnalyzerImageV1[] images = rows.EnumerateArray().Select(row =>
    {
        string path = (row.TryGetProperty("path", out JsonElement pathElement) ? pathElement : row.GetProperty("Path"))
            .GetString() ?? throw new InvalidDataException("Analyzer path is absent.");
        string sha256 = (row.TryGetProperty("sha256", out JsonElement shaElement) ? shaElement : row.GetProperty("Sha256"))
            .GetString() ?? throw new InvalidDataException("Analyzer SHA is absent.");
        string manifestDirectory = Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
        if (Path.IsPathRooted(path) || path.Split(['/', '\\']).Any(part => part is ".." or "."))
            throw new InvalidDataException("Analyzer fixture path is not a safe relative path.");
        string filePath = Path.GetFullPath(Path.Combine(manifestDirectory, path.Replace('/', Path.DirectorySeparatorChar)));
        if (!filePath.StartsWith(manifestDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Analyzer fixture path escapes its manifest root.");
        return new CscAnalyzerImageV1(path, File.ReadAllBytes(filePath), sha256);
    }).ToArray();
    using JsonDocument projectCapture = JsonDocument.Parse(File.ReadAllBytes(args[2]));
    JsonElement projectRows = projectCapture.RootElement.GetProperty("snapshot")
        .GetProperty("generatorInputs").GetProperty("analyzers");
    CscAnalyzerImageV1[] evaluatedProjectInputs = projectRows.EnumerateArray().Select(row =>
    {
        string path = row.GetProperty("path").GetString() ??
            throw new InvalidDataException("Evaluated project analyzer path is absent.");
        string sha256 = row.GetProperty("sha256").GetString() ??
            throw new InvalidDataException("Evaluated project analyzer SHA is absent.");
        string base64 = row.GetProperty("base64").GetString() ??
            throw new InvalidDataException("Evaluated project analyzer bytes are absent.");
        return new CscAnalyzerImageV1(path, Convert.FromBase64String(base64), sha256);
    }).ToArray();
    CscAnalyzerCrosswalkV1.RunFixtures(images, evaluatedProjectInputs);
    Console.WriteLine("PASS Csc analyzer crosswalk: exact 8080 Csc and evaluated-project capture bytes plus complete/missing/hash/malformed fixtures; diagnostic-only, no attestation produced.");
    return 0;
}

if (args.Length == 1 && args[0] == "csc-analyzer-crosswalk-v2-fixture")
{
    CscAnalyzerCrosswalkV2ReaderFixtures.Run();
    Console.WriteLine("PASS Csc analyzer crosswalk v2 structural reader: exact external pins and ordered rows plus refusal mutations; DiagnosticOnly/NotAdmitted, no request integration.");
    return 0;
}

if (args.Length == 1 && args[0] == "target-resolved-analyzer-inventory-v1-fixture")
{
    CSharpHlsTargetResolvedAnalyzerInventoryV1ReaderFixtures.Run();
    Console.WriteLine("PASS target-resolved analyzer inventory v1 reader: run/capture/assets pins and ordered byte rows; execution and admission promotion refused.");
    return 0;
}

if (args.Length == 2 && args[0] == "target-resolved-analyzer-inventory-v3-current-run-fixture")
{
    CSharpHlsTargetResolvedAnalyzerInventoryV3CurrentRunFixtures.Run(args[1]);
    return 0;
}

if (args.Length == 1 && args[0] == "csc-analyzer-pe-role-classifier-v1-fixture")
{
    CscAnalyzerPeRoleClassifierDiagnosticV1Fixtures.Run();
    Console.WriteLine("PASS analyzer PE role classifier: exact byte pins; resolved direct/inherited Roslyn role ancestry; unresolved/malformed/mutated inputs remain Unknown, DiagnosticOnly/NotAdmitted.");
    return 0;
}

if (args.Length == 1 && args[0] == "csc-runtime-binding-closure-v1-fixture")
{
    CscRuntimeBindingClosureDiagnosticV1Fixtures.Run();
    Console.WriteLine("PASS Csc runtime binding closure graph: v1/v2 remain v5/v6-only; explicit v3 route accepts v7; unknown/unsupported versions refuse; requester/result ALC separation, exact image join and bounded failure classifications; DiagnosticOnly/NotAdmitted.");
    return 0;
}

if (args.Length == 1 && args[0] == "csc-runtime-image-bundle-v1-fixture")
{
    CscRuntimeImageBundleV1Fixtures.Run();
    return 0;
}

if (args.Length == 1 && args[0] == "csc-managed-load-observation-v3-fixture")
{
    CscManagedLoadObservationV3Fixtures.Run();
    Console.WriteLine("PASS managed-load observation v3: canonical activity IDs accepted; malformed IDs and row shapes refused; no binder pairing inferred.");
    return 0;
}

if (args.Length == 1 && args[0] == "csc-analyzer-invocation-crosswalk-v1-fixture")
{
    CscAnalyzerInvocationCrosswalkDiagnosticV1Fixtures.Run();
    Console.WriteLine("PASS Csc analyzer invocation crosswalk: role-correct coverage, explicit incomplete mapping, and malformed/mutated input refusal; DiagnosticOnly/NotAdmitted.");
    return 0;
}

if (args.Length == 1 && args[0] == "retained-analyzer-capture-reader-v1-fixture")
{
    CscRetainedAnalyzerCaptureReaderV1Fixtures.Run();
    Console.WriteLine("PASS retained analyzer capture reader: exact run/response/Csc joins, unchanged refusal status, and mutated-byte/admission refusal; DiagnosticOnly/NotAdmitted.");
    return 0;
}

if (args.Length == 1 && args[0] == "retained-analyzer-capture-reader-v2-fixture")
{
    CscRetainedAnalyzerCaptureReaderV2Fixtures.Run();
    return 0;
}

if (args.Length == 1 && args[0] == "generated-output-capture-fixture")
{
    GeneratedOutputCaptureReceiptFixtures.Run();
    Console.WriteLine("PASS generated-output receipt join: valid nonempty and empty receipts accepted diagnostically; missing, refused and mutated receipts rejected.");
    return 0;
}

if (args.Length == 1 && args[0] == "generated-output-capture-v2-fixture")
{
    CscGeneratedOutputCaptureRunJoinV2Fixtures.Run();
    Console.WriteLine("PASS generated-output capture v2 shared Core/HB diagnostic reader: exact run/node/invocation pins, captured bytes and empty-inventory non-promotion verified.");
    return 0;
}

if (args.Length == 3 && args[0] == "generated-output-capture-run-join-v1-fixture")
    return CscGeneratedOutputCaptureRunJoinV1Fixtures.Run(args[1], args[2]);

if (args.Length == 7 && args[0] == "generated-output-capture-join-fixture")
{
    GeneratedOutputCaptureReceiptFixtures.JoinProbeJsonl(args[1], args[2], args[3], args[4], args[5], args[6]);
    Console.WriteLine("PASS HB CscLaunchProbe JSONL and generated-output receipt pair validated DiagnosticOnly/NotAdmitted.");
    return 0;
}

if (args.Length == 3 && args[0] == "csc-analyzer-crosswalk-v2-fresh-run")
{
    CscAnalyzerCrosswalkV2ReaderFixtures.RunFreshRun(args[1], args[2]);
    Console.WriteLine("PASS fresh-run v2 analyzer crosswalk: run-manifest pins, current Csc analyzer bytes, v1 role assertions and DiagnosticOnly v2 sidecar are bound; no admission.");
    return 0;
}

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
    "appcontainer-root-anchor-probe" or "appcontainer-identity-probe")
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

if (args.Length == 1 && args[0] == "pinned-sdk-selection-fixture")
{
    string repositoryRoot = FindPinnedSdkRepositoryRoot(AppContext.BaseDirectory);
    string globalPath = Path.Combine(repositoryRoot, "global.json");
    using JsonDocument global = JsonDocument.Parse(File.ReadAllBytes(globalPath));
    string expected = global.RootElement.GetProperty("sdk").GetProperty("version").GetString()
        ?? throw new InvalidDataException("global.json SDK version is missing.");
    string currentDirectory = Directory.GetCurrentDirectory();
    string cwdVersion = ResolveDotnetSdkVersion(host, currentDirectory);
    string pinnedVersion = ResolveDotnetSdkVersion(host, repositoryRoot);
    if (pinnedVersion != expected)
        throw new InvalidOperationException($"Pinned SDK fixture mismatch: expected {expected}, got {pinnedVersion}.");
    Console.WriteLine("SDK_SELECTION_FIXTURE " + JsonSerializer.Serialize(new
    {
        currentDirectory,
        repositoryRoot,
        cwdDiffersFromRepositoryRoot = !string.Equals(Path.GetFullPath(currentDirectory), repositoryRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal),
        cwdSdkVersion = cwdVersion,
        expectedSdkVersion = expected,
        pinnedRepositorySdkVersion = pinnedVersion,
        globalJsonSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(globalPath)))
    }));
    return 0;
}

if (args.Length == 2 && args[0] == "csc-target-input-bundle-v1-fixture")
{
    Dictionary<string, ReadOnlyMemory<byte>> images = CscTargetInputBundleV1.Load(args[1], out byte[] receipt);
    Console.WriteLine("PASS HB target-input bundle v1: " + JsonSerializer.Serialize(new
    {
        receiptBytes = receipt.Length,
        receiptSha256 = Convert.ToHexStringLower(SHA256.HashData(receipt)),
        capturedImageCount = images.Count,
        capturedImageBytes = images.Values.Sum(image => (long)image.Length),
        qualification = "DiagnosticOnly",
        admission = "NotAdmitted"
    }));
    return 0;
}

if (args.Length == 1 && args[0] == "csc-target-input-bundle-v2-fixture")
{
    CscTargetInputBundleV2Fixtures.Run();
    return 0;
}

string? runArtifactsDirectory = null;
string targetSelector = Environment.GetEnvironmentVariable("CW_8080_TARGET_SELECTOR") ?? "GetLow";
if (targetSelector is not ("GetLow" or "GetValue"))
{
    Console.Error.WriteLine("CW_8080_TARGET_SELECTOR must be GetLow or GetValue.");
    return 2;
}
if (Environment.GetEnvironmentVariable("CW_RUN_8080_OFFLINE_RESTORE") == "1")
{
    string artifactRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "csharp-hls"));
    runArtifactsDirectory = Path.Combine(artifactRoot, "runs", DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(runArtifactsDirectory);
    Environment.SetEnvironmentVariable("CW_8080_RUN_ARTIFACTS_DIR", runArtifactsDirectory);
    Console.WriteLine("APP_CONTAINER_8080_RUN_ARTIFACTS " + runArtifactsDirectory);
}

WindowsAppContainerProcessHostV1.SandboxLease lease = WindowsAppContainerProcessHostV1.CreateFreshSandbox();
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
    WindowsAppContainerProcessHostV1.Request baseRequest = Request(lease, "appcontainer-probe", assembly, probeResult, outside, port, tools, app, output, temp, localAppData, userProfile);
    (string ReadGrantSetSha256, string WriteGrantSetSha256) declaredGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(baseRequest);
    (string ReadGrantSetSha256, string WriteGrantSetSha256) reverseGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(baseRequest with
    {
        ReadRoots = baseRequest.ReadRoots.Reverse().ToImmutableArray(),
        WriteRoots = baseRequest.WriteRoots.Reverse().ToImmutableArray()
    });
    (string ReadGrantSetSha256, string WriteGrantSetSha256) normalizedGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(baseRequest with
    {
        ReadRoots = baseRequest.ReadRoots.Select(grant => new WindowsAppContainerProcessHostV1.DirectoryGrant(
            grant.Path.Replace('\\', '/').ToLowerInvariant())).ToImmutableArray(),
        WriteRoots = baseRequest.WriteRoots.Select(grant => new WindowsAppContainerProcessHostV1.DirectoryGrant(
            grant.Path.Replace('\\', '/').ToLowerInvariant())).ToImmutableArray()
    });
    if (declaredGrantDigests != reverseGrantDigests || declaredGrantDigests != normalizedGrantDigests ||
        declaredGrantDigests.ReadGrantSetSha256 == declaredGrantDigests.WriteGrantSetSha256 ||
        declaredGrantDigests.ReadGrantSetSha256.Length != 64 || declaredGrantDigests.WriteGrantSetSha256.Length != 64)
        throw new InvalidOperationException("Grant-set digests are not order-independent, normalized, SHA-256, or direction-separated.");
    (string ReadGrantSetSha256, string WriteGrantSetSha256) changedReadGrant = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(baseRequest with
    {
        ReadRoots = baseRequest.ReadRoots.SetItem(0,
            new WindowsAppContainerProcessHostV1.DirectoryGrant(baseRequest.ReadRoots[0].Path + "-changed"))
    });
    if (changedReadGrant.ReadGrantSetSha256 == declaredGrantDigests.ReadGrantSetSha256 ||
        changedReadGrant.WriteGrantSetSha256 != declaredGrantDigests.WriteGrantSetSha256)
        throw new InvalidOperationException("Grant-set digest did not isolate a read-grant mutation to the read direction.");
    Console.WriteLine("PASS host-declared grant-set hash is domain-separated, normalized, order-independent, and mutation-sensitive.");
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
    string identityMarker = Path.Combine(output, "suspended-child-identity.json");
    WindowsAppContainerProcessHostV1.SuspendedChildIdentity? observedIdentity = null;
    WindowsAppContainerProcessHostV1.Request identityRequest = baseRequest with
    {
        Arguments = ["appcontainer-identity-probe", identityMarker],
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        Environment = baseRequest.Environment.Add("CW_PROBE_JUNCTION_OUTPUT", outputJunction),
        SuspendedChildCreated = identity =>
        {
            if (File.Exists(identityMarker))
                throw new InvalidOperationException("Child wrote its marker before the suspended-child hook.");
            using Process child = Process.GetProcessById(checked((int)identity.ProcessId));
            if (child.HasExited || child.StartTime.ToUniversalTime().ToFileTimeUtc() != identity.CreationTimeFileTimeUtc)
                throw new InvalidOperationException("Suspended-child identity did not match the live process start time.");
            observedIdentity = identity;
        }
    };
    WindowsAppContainerProcessHostV1.Result identityRun = WindowsAppContainerProcessHostV1.Run(identityRequest);
    (string ReadGrantSetSha256, string WriteGrantSetSha256) identityDeclaredGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(identityRequest);
    if (identityRun.Status != "CandidateOnly" || !identityRun.IsSuccessfulIsolatedCandidate() || identityRun.ExitCode != 0 || !File.Exists(identityMarker) ||
        observedIdentity is null || !identityRun.AppContainerProfileDeleted || !identityRun.JobClosed ||
        !identityRun.AclsRestored || identityRun.ProcessId != observedIdentity.ProcessId ||
        identityRun.CreationTimeFileTimeUtc != observedIdentity.CreationTimeFileTimeUtc ||
        identityRun.ReadGrantSetSha256 != identityDeclaredGrantDigests.ReadGrantSetSha256 ||
        identityRun.WriteGrantSetSha256 != identityDeclaredGrantDigests.WriteGrantSetSha256 ||
        identityRun.AppliedActiveProcessLimit != identityRequest.ActiveProcessLimit ||
        identityRun.AppliedJobMemoryLimitBytes != identityRequest.JobMemoryLimitBytes ||
        identityRun.AppliedTimeoutMilliseconds != identityRequest.TimeoutSeconds * 1000 ||
        !identityRun.ProcessCreated || identityRun.CapabilityCountPassedToCreateProcess != 0 ||
        !identityRun.ProcessAssignedToJob || !identityRun.ProcessResumed ||
        !identityRun.JobLimitsConfigured || identityRun.Cancelled || identityRun.Execution != "NotEstablished")
        throw new InvalidOperationException("Suspended-child identity handoff failed: " +
            string.Join(" | ", identityRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(identityRun));
    if ((identityRun with { CapabilityCountPassedToCreateProcess = null }).IsSuccessfulIsolatedCandidate() ||
        (identityRun with { CapabilityCountPassedToCreateProcess = 1 }).IsSuccessfulIsolatedCandidate() ||
        (identityRun with { AppContainerProfileDeleted = false }).IsSuccessfulIsolatedCandidate() ||
        (identityRun with { JobClosed = false }).IsSuccessfulIsolatedCandidate() ||
        (identityRun with { AclsRestored = false }).IsSuccessfulIsolatedCandidate() ||
        (identityRun with { ExternalWorkingDirectoryAliasRemoved = false }).IsSuccessfulIsolatedCandidate())
        throw new InvalidOperationException("A cleanup failure can be mistaken for successful isolated execution.");
    using (JsonDocument identityDocument = JsonDocument.Parse(File.ReadAllBytes(identityMarker)))
        if (identityDocument.RootElement.GetProperty("processId").GetUInt32() != observedIdentity.ProcessId)
            throw new InvalidOperationException("Suspended-child callback identity did not map to the launched child PID.");
    Console.WriteLine("PASS host identity hook observed the exact AppContainer child while suspended, before its marker write.");

    string callbackFailureMarker = Path.Combine(output, "suspended-child-callback-failure.json");
    WindowsAppContainerProcessHostV1.SuspendedChildIdentity? failedCallbackIdentity = null;
    WindowsAppContainerProcessHostV1.Result callbackFailureRun = WindowsAppContainerProcessHostV1.Run(baseRequest with
    {
        Arguments = ["appcontainer-identity-probe", callbackFailureMarker],
        DirectoryJunctions = [new("app/authorized-output-junction", "output")],
        Environment = baseRequest.Environment.Add("CW_PROBE_JUNCTION_OUTPUT", outputJunction),
        SuspendedChildCreated = identity =>
        {
            failedCallbackIdentity = identity;
            if (File.Exists(callbackFailureMarker))
                throw new InvalidOperationException("Child ran before the failing hook.");
            throw new InvalidOperationException("intentional suspended-child callback failure");
        }
    });
    if (callbackFailureRun.Status != "Refused" || callbackFailureRun.IsSuccessfulIsolatedCandidate() || callbackFailureRun.ExitCode is not null ||
        File.Exists(callbackFailureMarker) || failedCallbackIdentity is null ||
        callbackFailureRun.ProcessId != failedCallbackIdentity.ProcessId ||
        callbackFailureRun.CreationTimeFileTimeUtc != failedCallbackIdentity.CreationTimeFileTimeUtc ||
        !callbackFailureRun.ProcessCreated || callbackFailureRun.CapabilityCountPassedToCreateProcess != 0 ||
        !callbackFailureRun.ProcessAssignedToJob || callbackFailureRun.ProcessResumed ||
        callbackFailureRun.AppliedTimeoutMilliseconds is not null ||
        callbackFailureRun.Diagnostics.All(message => !message.Contains("Suspended child identity callback failed", StringComparison.Ordinal)) ||
        !callbackFailureRun.AppContainerProfileDeleted || !callbackFailureRun.JobClosed ||
        !callbackFailureRun.AclsRestored || IsSameProcessRunning(failedCallbackIdentity))
        throw new InvalidOperationException("Throwing suspended-child callback did not fail closed and clean up the child: " +
            string.Join(" | ", callbackFailureRun.Diagnostics) + " | result=" + JsonSerializer.Serialize(callbackFailureRun));
    Console.WriteLine("PASS throwing identity hook prevented resume and terminated/cleaned the assigned child.");

    WindowsAppContainerProcessHostV1.Request ungrantedNuGetCache = baseRequest with
    {
        Environment = baseRequest.Environment.Add("NUGET_PACKAGES", Path.GetTempPath())
    };
    WindowsAppContainerProcessHostV1.Result ungrantedNuGetCacheResult = WindowsAppContainerProcessHostV1.Run(ungrantedNuGetCache);
    if (ungrantedNuGetCacheResult.Status != "Refused" || ungrantedNuGetCacheResult.ExitCode is not null ||
        ungrantedNuGetCacheResult.AppContainerProfileDeleted)
        throw new InvalidOperationException("Out-of-sandbox NUGET_PACKAGES environment path was not refused before process creation.");
    Console.WriteLine("PASS NUGET_PACKAGES environment path outside explicit sandbox read grants refused before launch.");
    WindowsAppContainerProcessHostV1.Request ungrantedProgramFiles = baseRequest with
    {
        Environment = baseRequest.Environment.Add("PROGRAMFILES(X86)", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86))
    };
    WindowsAppContainerProcessHostV1.Result ungrantedProgramFilesResult = WindowsAppContainerProcessHostV1.Run(ungrantedProgramFiles);
    if (ungrantedProgramFilesResult.Status != "Refused" || ungrantedProgramFilesResult.ExitCode is not null ||
        ungrantedProgramFilesResult.AppContainerProfileDeleted)
        throw new InvalidOperationException("Out-of-sandbox PROGRAMFILES(X86) environment path was not refused before process creation.");
    Console.WriteLine("PASS PROGRAMFILES(X86) environment path outside explicit sandbox read grants refused before launch.");
    string externalStartupHook = Path.Combine(Path.GetTempPath(), "cw-startup-hook-outside-grant-" + Guid.NewGuid().ToString("N") + ".dll");
    File.WriteAllBytes(externalStartupHook, [0x4D, 0x5A]);
    try
    {
        WindowsAppContainerProcessHostV1.Request ungrantedStartupHook = baseRequest with
        {
            Environment = baseRequest.Environment.Add("DOTNET_STARTUP_HOOKS", externalStartupHook)
        };
        WindowsAppContainerProcessHostV1.Result ungrantedStartupHookResult =
            WindowsAppContainerProcessHostV1.Run(ungrantedStartupHook);
        if (ungrantedStartupHookResult.Status != "Refused" || ungrantedStartupHookResult.ExitCode is not null ||
            ungrantedStartupHookResult.AppContainerProfileDeleted)
            throw new InvalidOperationException("Out-of-sandbox DOTNET_STARTUP_HOOKS path was not refused before launch: " +
                JsonSerializer.Serialize(ungrantedStartupHookResult));
        Console.WriteLine("PASS DOTNET_STARTUP_HOOKS path outside explicit read grants refused before launch.");
    }
    finally { if (File.Exists(externalStartupHook)) File.Delete(externalStartupHook); }
    WindowsAppContainerProcessHostV1.Request request = baseRequest with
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
    WindowsAppContainerProcessHostV1.Request overlappingGrants = request with { ReadRoots = [new(tools), new(app), new(output)] };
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
    WindowsAppContainerProcessHostV1.Request fileProbeRequest = Request(lease, "appcontainer-file-write-probe", assembly,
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
    WindowsAppContainerProcessHostV1.Request fileFailureRequest = Request(lease, "appcontainer-file-write-fail-probe", assembly,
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

    string coreRepositoryRoot = FindPinnedSdkRepositoryRoot(AppContext.BaseDirectory);
    string globalJsonPath = Path.Combine(coreRepositoryRoot, "global.json");
    EnsureNoReparsePath(globalJsonPath);
    using JsonDocument globalJson = JsonDocument.Parse(File.ReadAllBytes(globalJsonPath));
    string expectedSdkVersion = globalJson.RootElement.GetProperty("sdk").GetProperty("version").GetString()
        ?? throw new InvalidDataException("Pinned global.json has no SDK version.");
    string rollForward = globalJson.RootElement.GetProperty("sdk").GetProperty("rollForward").GetString()
        ?? throw new InvalidDataException("Pinned global.json has no rollForward policy.");
    if (rollForward != "disable")
        throw new InvalidDataException("AppContainer SDK staging requires the repository global.json to disable roll-forward.");
    string callerCwd = Directory.GetCurrentDirectory();
    string cwdResolvedSdk = ResolveDotnetSdkVersion(host, callerCwd);
    string sdkVersion = ResolveDotnetSdkVersion(host, coreRepositoryRoot);
    if (sdkVersion != expectedSdkVersion || !Version.TryParse(sdkVersion, out _))
        throw new InvalidOperationException($"Repository-pinned SDK mismatch: global.json requires {expectedSdkVersion}, dotnet selected {sdkVersion}.");
    Console.WriteLine("SDK_SELECTION " + JsonSerializer.Serialize(new
    {
        callerWorkingDirectory = callerCwd,
        callerWorkingDirectoryDiffersFromPinnedRepository = !string.Equals(Path.GetFullPath(callerCwd), coreRepositoryRoot,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal),
        callerCwdSdkVersion = cwdResolvedSdk,
        pinnedRepositoryRoot = coreRepositoryRoot,
        globalJsonSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(globalJsonPath))),
        expectedSdkVersion,
        rollForward,
        selectedSdkVersion = sdkVersion
    }));
    string sdk = Path.Combine(systemDotnet, "sdk", sdkVersion);
    if (Environment.GetEnvironmentVariable("CW_RUN_SYNTHETIC_OFFLINE_RESTORE") == "1")
    {
    string stagedSdkRoot = Path.Combine(root, "staged-sdk-closure");
    Directory.CreateDirectory(stagedSdkRoot);
        List<CscOfflineRestoreClosureStagerV1.FilePin> sdkPins = new List<CscOfflineRestoreClosureStagerV1.FilePin>();
    void PinFile(string sourcePath, string stagePath, string group)
    {
        string full = Path.GetFullPath(sourcePath);
        string sourceRelative = Path.GetRelativePath(Path.GetPathRoot(full)!, full).Replace('\\', '/');
            FileInfo info = new FileInfo(full);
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
    string targetingPackVersion = Environment.Version.ToString();
    string referencePackRoot = Path.Combine(systemDotnet, "packs", "Microsoft.NETCore.App.Ref");
    string referencePack = Path.Combine(referencePackRoot, targetingPackVersion);
    if (!Directory.Exists(Path.Combine(referencePack, "ref", "net" + Environment.Version.Major + ".0")))
        throw new DirectoryNotFoundException("Matching SDK targeting pack is required: " + referencePack);
    string referencePackVersion = Path.GetFileName(referencePack);
    PinFile(Path.Combine(systemDotnet, "dotnet.exe"), "dotnet.exe", "host");
    PinTree(fxrSource, "host/fxr/" + fxrVersion, "host");
    PinTree(sdk, "sdk/" + sdkVersion, "sdk");
    if (Directory.Exists(sdkManifest)) PinTree(sdkManifest, "sdk-manifests/" + sdkVersion, "sdk-manifest");
    PinTree(runtimeSource, "shared/Microsoft.NETCore.App/" + Environment.Version, "shared-framework");
    PinTree(referencePack, "packs/Microsoft.NETCore.App.Ref/" + referencePackVersion, "reference-pack");
    foreach (string frameworkPackName in new[] { "Microsoft.AspNetCore.App.Ref", "Microsoft.WindowsDesktop.App.Ref" })
    {
        string frameworkPack = Path.Combine(systemDotnet, "packs", frameworkPackName, targetingPackVersion);
        if (!Directory.Exists(frameworkPack))
            throw new DirectoryNotFoundException("Matching synthetic restore reference pack is required: " + frameworkPack);
        PinTree(frameworkPack, "packs/" + frameworkPackName + "/" + Environment.Version, "reference-pack");
    }
    string packageCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
    string seedPackage = Directory.EnumerateFiles(packageCache, "*.nupkg", SearchOption.AllDirectories).First();
    PinFile(seedPackage, "nuget/packages/.synthetic-seed/" + Path.GetFileName(seedPackage), "nuget-package");
    long pinnedBytes = sdkPins.Sum(pin => pin.Bytes);
        CscOfflineRestoreClosureStagerV1.Manifest sdkManifestPin = new CscOfflineRestoreClosureStagerV1.Manifest(CscOfflineRestoreClosureStagerV1.Schema,
        "CandidateOfflineRestoreClosurePin", sdkVersion, Environment.Version.ToString(), "x64", "nuget/packages",
        sdkPins.ToImmutableArray(), pinnedBytes);
    byte[] sdkManifestBytes = JsonSerializer.SerializeToUtf8Bytes(sdkManifestPin);
    CscOfflineRestoreClosureStagerV1.Result stagedSdk = CscOfflineRestoreClosureStagerV1.Stage(
        new(sdkManifestBytes, Convert.ToHexStringLower(SHA256.HashData(sdkManifestBytes)),
            Path.GetPathRoot(Path.GetFullPath(Path.Combine(systemDotnet, "dotnet.exe")))!, root, stagedSdkRoot));
    string approvedSdkManifestSha256 = "7011c468f74aa48909ee611912fed107dcc9f541cbff4e3256aee51249979525";
    string? callerSdkManifestSha256 = Environment.GetEnvironmentVariable("CW_8080_SDK_MANIFEST_SHA256");
    string sdkManifestPinDisposition = stagedSdk.ManifestSha256 == approvedSdkManifestSha256
        ? "ApprovedObserverManifestPin"
        : callerSdkManifestSha256 is { Length: 64 } && callerSdkManifestSha256.All(char.IsAsciiHexDigit) &&
          callerSdkManifestSha256 == callerSdkManifestSha256.ToLowerInvariant() && callerSdkManifestSha256 == stagedSdk.ManifestSha256
            ? "CallerManifestPinCandidateOnly" : "EvidenceUnavailable";
    Console.WriteLine("SDK_MANIFEST_SELECTION " + JsonSerializer.Serialize(new
    {
        pinnedObserverSha256 = approvedSdkManifestSha256,
        callerPinSha256 = callerSdkManifestSha256,
        stagedManifestSha256 = stagedSdk.ManifestSha256,
        disposition = sdkManifestPinDisposition,
        closureCompleteness = stagedSdk.ClosureCompleteness,
        provenance = stagedSdk.Provenance
    }));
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
    string appRefPackageDirectory = Environment.GetEnvironmentVariable("CW_8080_APPREF_PACKAGE_DIR")
        ?? throw new InvalidOperationException("CW_8080_APPREF_PACKAGE_DIR is required for the pinned offline reference-pack packages.");
    string syntheticOfflineFeed = Path.Combine(restoreProject, "offline-feed");
    Directory.CreateDirectory(syntheticOfflineFeed);
    _ = CopyPinnedPackage("microsoft.windowsdesktop.app.ref.11.0.1.nupkg",
        "c6f63f756af9193f02d737782aca51a7c503a34c8d37bdad50099bd159239a26", syntheticOfflineFeed);
    _ = CopyPinnedPackage("microsoft.aspnetcore.app.ref.11.0.1.nupkg",
        "536a5e42351c018a34915986a9f6798845f879d0cca01454037ad8625af478d1", syntheticOfflineFeed);
    Directory.CreateDirectory(restoreObj);
    Directory.CreateDirectory(restorePackages);
    File.WriteAllText(Path.Combine(restoreProject, "RestoreProbe.csproj"),
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net" + Environment.Version.Major + ".0</TargetFramework></PropertyGroup></Project>", new UTF8Encoding(false));
    File.WriteAllText(Path.Combine(restoreProject, "NuGet.Config"),
        "<configuration><packageSources><clear /><add key=\"pinned-local\" value=\"" +
        System.Security.SecurityElement.Escape(syntheticOfflineFeed) + "\" /></packageSources></configuration>", new UTF8Encoding(false));
        WindowsAppContainerProcessHostV1.Request restoreRequest = new WindowsAppContainerProcessHostV1.Request(lease,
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

    string importFixture = Path.Combine(restoreProject, "import-observer-fixture");
    Directory.CreateDirectory(importFixture);
    string importProject = Path.Combine(importFixture, "ImportProbe.proj");
    string firstImport = Path.Combine(importFixture, "First.props");
    string secondImport = Path.Combine(importFixture, "Second.props");
    string secondOnlyImport = Path.Combine(importFixture, "SecondOnly.props");
    string sharedImport = Path.Combine(importFixture, "Shared.props");
    string observedSource = Path.Combine(importFixture, "Observed.cs");
    byte[] observedSourceBytes = "namespace ImportProbe; internal static class Observed { internal const int Value = 1; }"u8.ToArray();
    File.WriteAllBytes(observedSource, observedSourceBytes);
    File.WriteAllText(importProject,
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><IncludeShared>true</IncludeShared><TargetFramework>net11.0</TargetFramework><Configuration>Release</Configuration></PropertyGroup>" +
        "<ItemGroup><Compile Include=\"Observed.cs\" /><Reference Include=\"System.Runtime\" /></ItemGroup>" +
        "<Import Project=\"First.props\" /><Import Project=\"Second.props\" />" +
        "<Import Project=\"Shared.props\" Condition=\"'$(IncludeShared)' == 'false'\" /></Project>",
        new UTF8Encoding(false));
    File.WriteAllText(firstImport,
        "<Project><Import Project=\"Shared.props\" Condition=\"'$(IncludeShared)' == 'true'\" />" +
        "<Import Project=\"MissingNested.props\" Condition=\"Exists('MissingNested.props')\" /></Project>",
        new UTF8Encoding(false));
    File.WriteAllText(secondImport,
        "<Project><Import Project=\"SecondOnly.props\" /></Project>",
        new UTF8Encoding(false));
    File.WriteAllText(secondOnlyImport,
        "<Project><PropertyGroup><SecondImport>present</SecondImport></PropertyGroup></Project>",
        new UTF8Encoding(false));
    File.WriteAllText(sharedImport, "<Project><PropertyGroup><ProbeImport>present</ProbeImport></PropertyGroup></Project>",
        new UTF8Encoding(false));
    string observerRunnerDirectory = Path.Combine(restoreProject, "msbuild-import-observer-runner");
    CopyDirectory(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), observerRunnerDirectory);
    string observerRunnerAssembly = Path.Combine(observerRunnerDirectory, "CircuitWeave.WindowsAppContainerHost.Tests.dll");
    string observerOutput = Path.Combine(output, "synthetic-msbuild-import-observation.json");
    byte[] importProjectBytes = File.ReadAllBytes(importProject);
    byte[] sharedImportBytes = File.ReadAllBytes(sharedImport);
    byte[] observerRequest = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.msbuild-import-observation-request/v1",
        sdkVersion,
        sdkManifestSha256 = stagedSdk.ManifestSha256,
        projectRelativePath = Path.GetRelativePath(root, importProject).Replace('\\', '/'),
        projectBytes = importProjectBytes.LongLength,
        projectSha256 = Convert.ToHexStringLower(SHA256.HashData(importProjectBytes)),
        expectedImportRelativePath = Path.GetRelativePath(root, sharedImport).Replace('\\', '/'),
        expectedImportBytes = sharedImportBytes.LongLength,
        expectedImportSha256 = Convert.ToHexStringLower(SHA256.HashData(sharedImportBytes)),
        maxResolvedImports = 128,
        maxInputBytes = 8 * 1024 * 1024,
        maxTotalInputBytes = 32 * 1024 * 1024,
        maxOutputBytes = 1024 * 1024,
        prohibitedActions = new[] { "Build", "targets", "restore", "Csc" }
    });
    string observerRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(observerRequest));
    WindowsAppContainerProcessHostV1.Result importObserverRun = WindowsAppContainerProcessHostV1.Run(
        restoreRequest with
        {
            Arguments = [observerRunnerAssembly, "msbuild-import-observer-probe", importProject,
                stagedSdkRoot, sdkVersion, observerOutput],
            WorkingDirectory = restoreProject,
            ActiveProcessLimit = 1,
            TimeoutSeconds = 120,
            JobMemoryLimitBytes = 1536L << 20
        });
    if (importObserverRun.Status != "CandidateOnly" || importObserverRun.ExitCode != 0 || importObserverRun.TimedOut ||
        !importObserverRun.AppContainerProfileDeleted || !importObserverRun.JobClosed || !importObserverRun.AclsRestored ||
        !File.Exists(observerOutput))
        throw new InvalidOperationException("Synthetic ProjectCollection import observer failed in AppContainer: " +
            JsonSerializer.Serialize(importObserverRun));
    byte[] observerOutputBytes = File.ReadAllBytes(observerOutput);
    if (observerOutputBytes.Length > 1024 * 1024)
        throw new InvalidDataException("Synthetic ProjectCollection observer output exceeded its parent-side bound.");
    string importEvidenceDirectory = Path.Combine(Directory.GetCurrentDirectory(), "TempEnv",
        "msbuild-import-observation-appcontainer-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture));
    Directory.CreateDirectory(importEvidenceDirectory);
    File.WriteAllBytes(Path.Combine(importEvidenceDirectory, "request.json"), observerRequest);
    File.WriteAllBytes(Path.Combine(importEvidenceDirectory, "observation.json"), observerOutputBytes);
    using (JsonDocument observedImports = JsonDocument.Parse(observerOutputBytes))
    {
        JsonElement observation = observedImports.RootElement;
        JsonElement resolvedImports = observation.GetProperty("resolvedImports");
        JsonElement evaluatedNode = observation.GetProperty("evaluatedProjectNodes").EnumerateArray().Single();
        JsonElement evaluatedItems = evaluatedNode.GetProperty("evaluatedItems");
        bool compileInventoryBound = evaluatedItems.EnumerateArray().Any(row =>
            row.GetProperty("itemType").GetString() == "Compile" &&
            row.GetProperty("evaluatedInclude").GetString() == "Observed.cs" &&
            row.GetProperty("observedRelativePath").GetString() == Path.GetRelativePath(root, observedSource).Replace('\\', '/') &&
            row.GetProperty("observedBytes").GetInt64() == observedSourceBytes.LongLength &&
            row.GetProperty("observedSha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(observedSourceBytes)) &&
            row.GetProperty("fileObservation").GetString() == "ExactSandboxFileBytesAtPostEvaluationRead");
        bool referenceInventoryPresent = evaluatedItems.EnumerateArray().Any(row =>
            row.GetProperty("itemType").GetString() == "Reference" && row.GetProperty("evaluatedInclude").GetString() == "System.Runtime");
        JsonElement attempts = observation.GetProperty("rootImportAttempts");
        JsonElement allAttempts = observation.GetProperty("importAttempts");
        bool expectedImportSeen = resolvedImports.EnumerateArray().Count(row =>
            row.GetProperty("importedRelativePath").GetString() == Path.GetRelativePath(root, sharedImport).Replace('\\', '/') &&
            row.GetProperty("importedBytes").GetInt64() == sharedImportBytes.LongLength &&
            row.GetProperty("importedSha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(sharedImportBytes))) == 1;
        bool secondImportSeen = resolvedImports.EnumerateArray().Any(row =>
            row.GetProperty("importedRelativePath").GetString() == Path.GetRelativePath(root, secondOnlyImport).Replace('\\', '/'));
        bool missingNestedAttemptNotResolved = allAttempts.EnumerateArray().Any(row =>
            row.GetProperty("importerRelativePath").GetString() == Path.GetRelativePath(root, firstImport).Replace('\\', '/') &&
            row.GetProperty("expression").GetString() == "MissingNested.props" &&
            row.GetProperty("condition").GetString()?.Contains("Exists", StringComparison.OrdinalIgnoreCase) == true &&
            row.GetProperty("resolvedEdge").ValueKind == JsonValueKind.False &&
            row.GetProperty("attemptObservation").GetString() == "NoResolvedEdgeObserved" &&
            (row.GetProperty("conditionEvaluation").GetString() is "Unavailable" or "PostEvaluationDiagnosticOnly"));
        bool nestedConditionalMatched = allAttempts.EnumerateArray().Any(row =>
            row.GetProperty("importerRelativePath").GetString() == Path.GetRelativePath(root, firstImport).Replace('\\', '/') &&
            row.GetProperty("expression").GetString() == "Shared.props" &&
            row.GetProperty("condition").GetString()?.Contains("IncludeShared", StringComparison.Ordinal) == true &&
            (row.GetProperty("conditionEvaluation").GetString() is "Unavailable" or "PostEvaluationDiagnosticOnly") &&
            row.GetProperty("resolvedEdge").ValueKind == JsonValueKind.True);
        bool rootSdkDeclarationObserved = attempts.EnumerateArray().Any(row =>
            row.GetProperty("declarationKind").GetString() == "ProjectSdkAttribute" &&
            row.GetProperty("importerRelativePath").GetString() == Path.GetRelativePath(root, importProject).Replace('\\', '/') &&
            row.GetProperty("expression").GetString() == "Microsoft.NET.Sdk" &&
            row.GetProperty("resolvedEdgeCount").GetInt32() == 2 &&
            row.GetProperty("resolvedEdge").ValueKind == JsonValueKind.True &&
            row.GetProperty("edgeCorrelation").GetString() == "Matched" &&
            row.GetProperty("attemptObservation").GetString() == "ResolvedSdkRootPropsAndTargetsObserved");
        string importProjectRelative = Path.GetRelativePath(root, importProject).Replace('\\', '/');
        string sdkDirectory = Path.Combine(stagedSdkRoot, "sdk", sdkVersion);
        string sdkRootRelative = Path.GetRelativePath(root, Path.Combine(sdkDirectory, "Sdks", "Microsoft.NET.Sdk"))
            .Replace('\\', '/');
        object[] exactRootSdkImports =
        [
            new { importedRelativePath = sdkRootRelative + "/Sdk/Sdk.props", importerRelativePath = importProjectRelative,
                projectExpression = "Sdk.props" },
            new { importedRelativePath = sdkRootRelative + "/Sdk/Sdk.targets", importerRelativePath = importProjectRelative,
                projectExpression = "Sdk.targets" }
        ];
        object[] mismatchedRootSdkImports =
        [
            new { importedRelativePath = "outside-sdk/Sdk/Sdk.props", importerRelativePath = importProjectRelative,
                projectExpression = "Sdk.props" },
            new { importedRelativePath = "outside-sdk/Sdk/Sdk.targets", importerRelativePath = importProjectRelative,
                projectExpression = "Sdk.targets" }
        ];
        (int Count, string Correlation, string Observation) mismatchedSdkPath =
            MsBuildImportObservationProbe.CorrelateRootSdkImports(importProjectRelative, "Microsoft.NET.Sdk", null,
                root, sdkDirectory, mismatchedRootSdkImports);
        (int Count, string Correlation, string Observation) versionedSdkDeclaration =
            MsBuildImportObservationProbe.CorrelateRootSdkImports(importProjectRelative, "Microsoft.NET.Sdk", "11.0.100",
                root, sdkDirectory, exactRootSdkImports);
        if (mismatchedSdkPath.Count != 0 || mismatchedSdkPath.Correlation != "NoResolvedEdge" ||
            versionedSdkDeclaration.Correlation != "NotCorrelated")
            throw new InvalidDataException("Root SDK correlation accepted an out-of-root or unsupported versioned declaration.");
        bool falseConditionDeclarationObserved = attempts.EnumerateArray().Any(row =>
            row.GetProperty("declarationKind").GetString() == "ExplicitImport" &&
            row.GetProperty("importerRelativePath").GetString() == Path.GetRelativePath(root, importProject).Replace('\\', '/') &&
            row.GetProperty("condition").GetString()?.Contains("IncludeShared", StringComparison.Ordinal) == true &&
            row.GetProperty("resolvedEdge").ValueKind == JsonValueKind.False &&
            row.GetProperty("attemptObservation").GetString() == "NoResolvedEdgeObserved");
        if (observation.GetProperty("schema").GetString() != "circuitweave.msbuild-import-observation/v2" ||
            observation.GetProperty("status").GetString() != "Observed" ||
            observation.GetProperty("scope").GetString() != "ResolvedEdgesOnly" ||
            observation.GetProperty("evaluationCoverage").GetString() != "LoadedRootOnly" ||
            evaluatedNode.GetProperty("globalProperties").GetArrayLength() != 0 ||
            evaluatedNode.GetProperty("targetFramework").GetString() != "net11.0" ||
            evaluatedNode.GetProperty("configuration").GetString() != "Release" ||
            !compileInventoryBound || !referenceInventoryPresent ||
            observation.GetProperty("unobservedEvaluationFacts").GetArrayLength() < 4 ||
            observation.GetProperty("sdkClosure").GetString() != "NotEstablished" ||
            observation.GetProperty("importAttemptCoverage").GetString() != "LoadedImportDeclarationsObservedNoHistoricalAttemptProof" ||
            observation.GetProperty("sdkVersion").GetString() != sdkVersion ||
            observation.GetProperty("targetExecutionRequested").GetBoolean() ||
            observation.GetProperty("cscRequested").GetBoolean() || resolvedImports.GetArrayLength() < 4 ||
            attempts.GetArrayLength() < 4 || !rootSdkDeclarationObserved || !falseConditionDeclarationObserved ||
            !expectedImportSeen || !secondImportSeen || !missingNestedAttemptNotResolved || !nestedConditionalMatched)
            throw new InvalidDataException("Synthetic ProjectCollection output did not match the bounded resolved-edge-only expectation. " +
                "resolvedImportCount=" + resolvedImports.GetArrayLength() + "; attemptCount=" + allAttempts.GetArrayLength() +
                "; expectedImportSeen=" + expectedImportSeen + "; secondImportSeen=" + secondImportSeen +
                "; missingNestedAttemptNotResolved=" + missingNestedAttemptNotResolved +
            "; nestedConditionalMatched=" + nestedConditionalMatched + "; rootSdkDeclarationObserved=" + rootSdkDeclarationObserved +
            "; falseConditionDeclarationObserved=" + falseConditionDeclarationObserved + "; observation=" +
                (observerOutputBytes.Length <= 16 * 1024 ? Encoding.UTF8.GetString(observerOutputBytes) : "<response over diagnostic bound>"));
        Console.WriteLine("PASS root SDK correlation matches exact props/targets and refuses wrong paths/versioned declarations; closure remains NotEstablished.");
    }
    byte[] changedObservedSourceBytes = "namespace ImportProbe; internal static class Observed { internal const int Value = 2; }"u8.ToArray();
    File.WriteAllBytes(observedSource, changedObservedSourceBytes);
    string changedInputObserverOutput = Path.Combine(output, "synthetic-msbuild-import-observation-changed-input.json");
    WindowsAppContainerProcessHostV1.Result changedInputObserverRun = WindowsAppContainerProcessHostV1.Run(
        restoreRequest with
        {
            Arguments = [observerRunnerAssembly, "msbuild-import-observer-probe", importProject,
                stagedSdkRoot, sdkVersion, changedInputObserverOutput],
            WorkingDirectory = restoreProject,
            ActiveProcessLimit = 1,
            TimeoutSeconds = 120,
            JobMemoryLimitBytes = 1536L << 20
        });
    if (changedInputObserverRun.Status != "CandidateOnly" || changedInputObserverRun.ExitCode != 0 ||
        changedInputObserverRun.TimedOut || !changedInputObserverRun.AppContainerProfileDeleted ||
        !changedInputObserverRun.JobClosed || !changedInputObserverRun.AclsRestored || !File.Exists(changedInputObserverOutput))
        throw new InvalidOperationException("Changed-input ProjectCollection diagnostic rerun failed: " + JsonSerializer.Serialize(changedInputObserverRun));
    using (JsonDocument changedInputObservation = JsonDocument.Parse(File.ReadAllBytes(changedInputObserverOutput)))
    {
        bool changedSourceObserved = changedInputObservation.RootElement.GetProperty("evaluatedProjectNodes")
            .EnumerateArray().Single().GetProperty("evaluatedItems").EnumerateArray().Any(row =>
                row.GetProperty("itemType").GetString() == "Compile" &&
                row.GetProperty("observedSha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(changedObservedSourceBytes)) &&
                row.GetProperty("observedSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(observedSourceBytes)));
        if (!changedSourceObserved || changedInputObservation.RootElement.GetProperty("sdkClosureComplete").GetBoolean())
            throw new InvalidDataException("Changed source bytes were not reported as a diagnostic delta or closure was promoted.");
    }
    File.WriteAllText(secondImport,
        "<Project><Import Project=\"Shared.props\" Condition=\"'$(IncludeShared)' == 'true'\" />" +
        "<Import Project=\"Shared.props\" Condition=\"'$(IncludeShared)' == 'true'\" /></Project>",
        new UTF8Encoding(false));
    string ambiguousObserverOutput = Path.Combine(output, "synthetic-msbuild-import-observation-ambiguous.json");
    WindowsAppContainerProcessHostV1.Result ambiguousObserverRun = WindowsAppContainerProcessHostV1.Run(
        restoreRequest with
        {
            Arguments = [observerRunnerAssembly, "msbuild-import-observer-probe", importProject,
                stagedSdkRoot, sdkVersion, ambiguousObserverOutput],
            WorkingDirectory = restoreProject,
            ActiveProcessLimit = 1,
            TimeoutSeconds = 120,
            JobMemoryLimitBytes = 1536L << 20
        });
    if (ambiguousObserverRun.Status != "CandidateOnly" || ambiguousObserverRun.ExitCode != 0 ||
        ambiguousObserverRun.TimedOut || !ambiguousObserverRun.AppContainerProfileDeleted ||
        !ambiguousObserverRun.JobClosed || !ambiguousObserverRun.AclsRestored || !File.Exists(ambiguousObserverOutput))
        throw new InvalidOperationException("Ambiguous nested-import observation did not fail closed in AppContainer: " +
            JsonSerializer.Serialize(ambiguousObserverRun));
    byte[] ambiguousObserverBytes = File.ReadAllBytes(ambiguousObserverOutput);
    File.WriteAllBytes(Path.Combine(importEvidenceDirectory, "ambiguous-observation.json"), ambiguousObserverBytes);
    using (JsonDocument ambiguousObservation = JsonDocument.Parse(ambiguousObserverBytes))
    {
        JsonElement ambiguousRoot = ambiguousObservation.RootElement;
        bool ambiguousDuplicate = ambiguousRoot.GetProperty("importAttempts").EnumerateArray().Any(row =>
            row.GetProperty("importerRelativePath").GetString() == Path.GetRelativePath(root, secondImport).Replace('\\', '/') &&
            row.GetProperty("expression").GetString() == "Shared.props" &&
            row.GetProperty("edgeCorrelation").GetString() == "Ambiguous" &&
            row.GetProperty("resolvedEdge").ValueKind == JsonValueKind.Null);
        if (ambiguousRoot.GetProperty("status").GetString() != "Incomplete" ||
            ambiguousRoot.GetProperty("scope").GetString() != "ResolvedEdgesOnly" ||
            ambiguousRoot.GetProperty("sdkClosureComplete").GetBoolean() ||
            ambiguousRoot.GetProperty("importAttemptCoverage").GetString() != "IncompleteAmbiguousCorrelation" ||
            !ambiguousDuplicate)
            throw new InvalidDataException("Duplicate same-line import sites were not represented as an incomplete correlation.");
    }
    byte[] observerHostReceipt = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.msbuild-import-observation-host-receipt/v1",
        status = "CandidateOnly",
        requestSha256 = observerRequestSha256,
        responseBytes = observerOutputBytes.Length,
        responseSha256 = Convert.ToHexStringLower(SHA256.HashData(observerOutputBytes)),
        isolation = importObserverRun.Isolation,
        execution = importObserverRun.Execution,
        admission = importObserverRun.Admission,
        importObserverRun.ExitCode,
        importObserverRun.TimedOut,
        importObserverRun.AppContainerProfileDeleted,
        importObserverRun.JobClosed,
        importObserverRun.AclsRestored,
        closure = "NotEstablished",
        productionCaptureChanged = false
    });
    File.WriteAllBytes(Path.Combine(importEvidenceDirectory, "host-receipt.json"), observerHostReceipt);
    Console.WriteLine("PASS synthetic ProjectCollection resolved-import probe ran inside capability-free AppContainer; SDK closure remains NotEstablished. " + importEvidenceDirectory);

    if (Environment.GetEnvironmentVariable("CW_RUN_8080_OFFLINE_RESTORE") == "1")
    {
        string sourceSnapshot = Environment.GetEnvironmentVariable("CW_8080_SNAPSHOT") ??
            throw new InvalidOperationException("CW_8080_SNAPSHOT is required for the isolated 8080 restore.");
        string packageInput = Environment.GetEnvironmentVariable("CW_8080_PACKAGE") ??
            throw new InvalidOperationException("CW_8080_PACKAGE is required for the isolated 8080 restore.");
        string sourceTreeSha256 = ComputeTreeSha256(sourceSnapshot);
        const string approvedSnapshotSha256 = "2b683885b75fed35339b020296989d57fab913a8a74824ce872dc40de54d9d21";
        string? callerSnapshotPin = Environment.GetEnvironmentVariable("CW_8080_SNAPSHOT_SHA256");
        string sourcePinDisposition;
        if (sourceTreeSha256 == approvedSnapshotSha256)
            sourcePinDisposition = "ApprovedSnapshotPin";
        else if (callerSnapshotPin is { Length: 64 } && callerSnapshotPin.All(char.IsAsciiHexDigit) &&
                 callerSnapshotPin == callerSnapshotPin.ToLowerInvariant() && callerSnapshotPin == sourceTreeSha256)
            sourcePinDisposition = "UnapprovedCallerSnapshotPinCandidateOnly";
        else
            throw new InvalidDataException("8080 source is neither the approved snapshot nor a caller-supplied SHA-256-pinned CandidateOnly snapshot.");
        if (sdkVersion != expectedSdkVersion || targetingPackVersion != Environment.Version.ToString() ||
            sdkManifestPinDisposition == "EvidenceUnavailable")
            throw new InvalidDataException("Staged SDK selection differs from the approved pin and no exact caller manifest pin was supplied.");
        string sandboxSource = Path.Combine(restoreProject, "8080-source");
        CopyDirectory(sourceSnapshot, sandboxSource);
        if (ComputeTreeSha256(sandboxSource) != sourceTreeSha256)
            throw new InvalidDataException("Copied 8080 source bytes differ from the frozen source snapshot.");
        string offlineFeed = Path.Combine(restoreProject, "offline-feed");
        Directory.CreateDirectory(offlineFeed);
            object[] offlineReferencePackages = new[]
        {
            CopyPinnedPackage("microsoft.windowsdesktop.app.ref.11.0.1.nupkg",
                "c6f63f756af9193f02d737782aca51a7c503a34c8d37bdad50099bd159239a26", offlineFeed),
            CopyPinnedPackage("microsoft.aspnetcore.app.ref.11.0.1.nupkg",
                "536a5e42351c018a34915986a9f6798845f879d0cca01454037ad8625af478d1", offlineFeed)
        };
        string feedPackage = Path.Combine(offlineFeed, Path.GetFileName(packageInput));
        string packageInputSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(packageInput)));
        if (packageInputSha256 != "8bf2e244848021a81502e342d7ae282f60f04c9d57a8c4e2ea5219293941fc71")
            throw new InvalidDataException("Offline package bytes differ from the authorized package pin.");
        File.Copy(packageInput, feedPackage);
        string feedPackageSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(feedPackage)));
        if (packageInputSha256 != feedPackageSha256)
            throw new InvalidDataException("Offline feed package bytes differ from the pinned input package.");
        string offlineConfig = Path.Combine(restoreProject, "8080-NuGet.Config");
        File.WriteAllText(offlineConfig, "<configuration><packageSources><clear /><add key=\"frozen-local\" value=\"" +
            System.Security.SecurityElement.Escape(offlineFeed) + "\" /></packageSources><packageSourceMapping><clear /></packageSourceMapping></configuration>",
            new UTF8Encoding(false));
        string projectPath = File.Exists(Path.Combine(sandboxSource, "emu8080.Core.csproj"))
            ? Path.Combine(sandboxSource, "emu8080.Core.csproj")
            : Path.Combine(sandboxSource, "emu8080.Core", "emu8080.Core.csproj");
        if (!File.Exists(projectPath)) throw new FileNotFoundException("Frozen emu8080.Core project was not found.", projectPath);
        // Keep restore outputs on the isolated build copy, beside the project, so
        // SDK capture can bind the exact project.assets.json without mutating the
        // frozen source snapshot or guessing a machine-local assets location.
        string projectObj = Path.Combine(Path.GetDirectoryName(projectPath)!, "obj");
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
            sourceTreeSha256, packageInputSha256, offlineReferencePackages, stagedSdk.ManifestSha256, sdkManifestPinDisposition,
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
            WindowsAppContainerProcessHostV1.Request projectRestoreRequest = new WindowsAppContainerProcessHostV1.Request(lease,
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
        string generatedCaptureDirectory = Path.Combine(buildOutput, "generated-output-capture");
        if (Directory.Exists(generatedCaptureDirectory) || File.Exists(generatedCaptureDirectory))
            throw new InvalidDataException("Fresh generated-output capture destination already exists.");
        string? cscProbeInputDirectory = Environment.GetEnvironmentVariable("CW_8080_CSC_PROBE_DIR");
        string? cscProbeDirectory = null;
        string? cscProbeTargetPath = null;
        string? cscProbeTargetSha256 = null;
        byte[]? cscProbeInputsManifestBytes = null;
        bool captureSameRunTargetInputs = Environment.GetEnvironmentVariable("CW_8080_SAME_RUN_TARGET_INPUT_CAPTURE") == "1";
string targetInputCaptureVersion = Environment.GetEnvironmentVariable("CW_8080_CSC_TARGET_INPUT_CAPTURE_VERSION") ?? "1";
if (targetInputCaptureVersion is not ("1" or "2"))
    throw new InvalidDataException("CW_8080_CSC_TARGET_INPUT_CAPTURE_VERSION must be 1 or 2.");
        string? targetInputHookPath = null;
        string? targetInputJournalPath = null;
        string? targetInputCaptureDirectory = null;
        string? targetInputNodeKey = null;
        string? targetInputHookSha256 = null;
        byte[]? targetInputHookBytes = null;
        byte[]? targetInputHookManifestBytes = null;
        byte[]? targetInputSidecarBytes = null;
        string? targetInputSidecarSha256 = null;
        Dictionary<string, ReadOnlyMemory<byte>> targetInputCapturedImages = new(StringComparer.Ordinal);
        string? targetInputExternalReceiptPath = null;
        string? cscLoadHookSource = Environment.GetEnvironmentVariable("CW_8080_CSC_LOAD_HOOK_DLL");
        string? cscLoadHookStagedPath = null;
        string? cscLoadObservationPath = null;
        string? cscLoadHookSha256 = null;
        byte[]? cscLoadHookBytes = null;
        byte[]? cscLoadHookManifestBytes = null;
        byte[]? cscManagedAssemblyObservationBytes = null;
        string? cscManagedAssemblyObservationSha256 = null;
        byte[]? cscRuntimeLoadJoinBytes = null;
        string? cscRuntimeLoadJoinSha256 = null;
        CscRuntimeImageBundleCaptureV1? cscRuntimeImageBundle = null;
        string? cscLoadResponseSha256 = null;
        int? cscLoadChildPid = null;
        int loadedCscAnalyzerImageCount = 0;
        Directory.CreateDirectory(buildOutput);
        List<string> buildArgumentList =
        [
            "build", projectPath, "--no-restore", "--framework", "net11.0", "--configuration", "Release", "--verbosity", "diagnostic",
            "-p:BaseIntermediateOutputPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:MSBuildProjectExtensionsPath=" + projectObj + Path.DirectorySeparatorChar,
            "-p:BaseOutputPath=" + buildOutput + Path.DirectorySeparatorChar,
            "-p:OutputPath=" + Path.Combine(buildOutput, "Release", "net" + Environment.Version.Major + ".0") + Path.DirectorySeparatorChar,
            "-p:RestorePackagesPath=" + projectPackages,
            "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "-p:BuildProjectReferences=false",
            "-p:EmitCompilerGeneratedFiles=true", "-p:CompilerGeneratedFilesOutputPath=" + generatedOutput,
            "-flp:logfile=" + buildLog + ";verbosity=diagnostic"
        ];
        ImmutableDictionary<string, string> buildEnvironment = projectRestoreRequest.Environment;
        if (captureSameRunTargetInputs)
        {
            if (runArtifactsDirectory is null || string.IsNullOrWhiteSpace(cscProbeInputDirectory))
                throw new InvalidOperationException("Same-run target-input capture requires artifact output and the pinned CscLaunchProbe.");
            string hookSource = Environment.GetEnvironmentVariable("CW_8080_CSC_TARGET_INPUT_CAPTURE_TARGETS")
                ?? throw new InvalidOperationException("CW_8080_CSC_TARGET_INPUT_CAPTURE_TARGETS is required for same-run target-input capture.");
            hookSource = Path.GetFullPath(hookSource);
            EnsureNoReparsePath(hookSource);
            targetInputHookBytes = File.ReadAllBytes(hookSource);
            if (targetInputHookBytes.Length is < 1 or > 128 * 1024)
                throw new InvalidDataException("HB target-input hook is missing, empty or oversized.");
            targetInputHookSha256 = Convert.ToHexStringLower(SHA256.HashData(targetInputHookBytes));
            string hookDirectory = Path.Combine(output, "csc-target-input-capture-hook");
            Directory.CreateDirectory(hookDirectory);
            targetInputHookPath = Path.Combine(hookDirectory, "CscTargetInputCapture.targets");
            if (File.Exists(targetInputHookPath)) throw new InvalidDataException("Staged target-input hook destination already exists.");
            File.WriteAllBytes(targetInputHookPath, targetInputHookBytes);
            if (!SHA256.HashData(File.ReadAllBytes(targetInputHookPath)).SequenceEqual(SHA256.HashData(targetInputHookBytes)))
                throw new InvalidDataException("Staged target-input hook bytes differ from their external input pin.");
            targetInputHookManifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-target-input-hook-input/v1",
                sourcePath = hookSource,
                stagedPath = "csc-target-input-capture-hook/CscTargetInputCapture.targets",
                byteLength = targetInputHookBytes.Length,
                sha256 = targetInputHookSha256,
                qualification = "DiagnosticOnly",
                admission = "NotAdmitted"
            });
            targetInputJournalPath = Path.Combine(output, "csc-target-input-manifest.tsv");
            targetInputCaptureDirectory = Path.Combine(output, "csc-target-input-capture");
            if (File.Exists(targetInputJournalPath) || Directory.Exists(targetInputCaptureDirectory) || File.Exists(targetInputCaptureDirectory))
                throw new InvalidDataException("Fresh same-run target-input journal or capture directory already exists.");
            Directory.CreateDirectory(targetInputCaptureDirectory);
            targetInputNodeKey = "emu8080.Core/net11.0/Release";
            string runId = Path.GetFileName(runArtifactsDirectory);
            buildArgumentList.Add("-p:CustomAfterMicrosoftCommonTargets=" + targetInputHookPath);
            buildArgumentList.Add("-p:CwCscTargetInputManifestPath=" + targetInputJournalPath);
            buildArgumentList.Add("-p:CwCscTargetInputCaptureVersion=" + targetInputCaptureVersion);
            buildArgumentList.Add("-p:CwCscRunId=" + runId);
            buildArgumentList.Add("-p:CwCscNodeKey=" + targetInputNodeKey);
        }
        if (!string.IsNullOrWhiteSpace(cscProbeInputDirectory))
        {
            string probeInputRoot = Path.GetFullPath(cscProbeInputDirectory);
            EnsureNoReparsePath(probeInputRoot);
            cscProbeDirectory = Path.Combine(output, "csc-launch-probe");
            Directory.CreateDirectory(cscProbeDirectory);
            string[] probeFiles = ["CscLaunchProbe.exe", "CscLaunchProbe.dll", "CscLaunchProbe.deps.json", "CscLaunchProbe.runtimeconfig.json"];
                List<object> probePins = new List<object>();
            foreach (string name in probeFiles)
            {
                string source = Path.Combine(probeInputRoot, name);
                EnsureNoReparsePath(source);
                byte[] bytes = File.ReadAllBytes(source);
                if (bytes.Length is < 1 or > 16 * 1024 * 1024)
                    throw new InvalidDataException("CscLaunchProbe input is missing, empty or oversized: " + name);
                string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
                string destination = Path.Combine(cscProbeDirectory, name);
                File.WriteAllBytes(destination, bytes);
                if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(destination))) != sha256)
                    throw new InvalidDataException("Staged CscLaunchProbe bytes differ from their source pin: " + name);
                probePins.Add(new { path = name, bytes = bytes.Length, sha256 });
            }
            cscProbeInputsManifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-launch-probe-inputs/v1",
                files = probePins
            });
            cscProbeTargetPath = Path.Combine(stagedSdkRoot, "sdk", sdkVersion, "Roslyn", "bincore", "csc.exe");
            EnsureNoReparsePath(cscProbeTargetPath);
            cscProbeTargetSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cscProbeTargetPath)));
            string probeLogDirectory = Path.Combine(output, "csc-launch-logs");
            string probeResponseDirectory = Path.Combine(output, "csc-launch-responses");
            string cscChildTempDirectory = Path.Combine(output, "csc-child-temp");
            Directory.CreateDirectory(probeLogDirectory);
            Directory.CreateDirectory(probeResponseDirectory);
            Directory.CreateDirectory(cscChildTempDirectory);
            buildArgumentList.Add("-p:CscToolPath=" + cscProbeDirectory);
            buildArgumentList.Add("-p:CscToolExe=CscLaunchProbe.exe");
            buildEnvironment = buildEnvironment
                .SetItem("CW_CSC_PROBE_TARGET_PATH", cscProbeTargetPath)
                .SetItem("CW_CSC_PROBE_EXPECTED_PATH", cscProbeTargetPath)
                .SetItem("CW_CSC_PROBE_EXPECTED_SHA256", cscProbeTargetSha256)
                .SetItem("CW_CSC_PROBE_LOG_DIRECTORY", probeLogDirectory)
                .SetItem("CW_CSC_PROBE_RSP_DIRECTORY", probeResponseDirectory)
                .SetItem("CW_CSC_PROBE_CHILD_TEMP", cscChildTempDirectory)
                .SetItem("CW_CSC_PROBE_GENERATED_OUTPUT_CAPTURE_DIRECTORY", generatedCaptureDirectory);
            if (captureSameRunTargetInputs)
            {
                buildEnvironment = buildEnvironment
                    .SetItem("CW_CSC_PROBE_TARGET_INPUTS_MANIFEST", targetInputJournalPath!)
                    .SetItem("CW_CSC_PROBE_TARGET_INPUTS_CAPTURE_DIRECTORY", targetInputCaptureDirectory!)
                    .SetItem("CW_CSC_PROBE_RUN_ID", Path.GetFileName(runArtifactsDirectory!))
                    .SetItem("CW_CSC_PROBE_NODE_KEY", targetInputNodeKey!);
            }
        }
        if (!string.IsNullOrWhiteSpace(cscLoadHookSource))
        {
            if (cscProbeDirectory is null)
                throw new InvalidDataException("Csc load observation requires the pinned Csc launch probe so its child PID and response snapshot can be joined.");
            string hookSource = Path.GetFullPath(cscLoadHookSource);
            EnsureNoReparsePath(hookSource);
            cscLoadHookBytes = File.ReadAllBytes(hookSource);
            if (cscLoadHookBytes.Length is < 1 or > 16 * 1024 * 1024)
                throw new InvalidDataException("Csc startup hook image is missing, empty or oversized.");
            cscLoadHookSha256 = Convert.ToHexStringLower(SHA256.HashData(cscLoadHookBytes));
            string hookDirectory = Path.Combine(root, "csc-load-hook");
            Directory.CreateDirectory(hookDirectory);
            cscLoadHookStagedPath = Path.Combine(hookDirectory, "CircuitWeave.CscAssemblyLoadStartupHookV1.dll");
            File.WriteAllBytes(cscLoadHookStagedPath, cscLoadHookBytes);
            if (Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cscLoadHookStagedPath))) != cscLoadHookSha256)
                throw new InvalidDataException("Staged Csc startup hook bytes differ from their source pin.");
            cscLoadObservationPath = Path.Combine(output, "csc-managed-assembly-load-observation.json");
            if (File.Exists(cscLoadObservationPath))
                throw new InvalidDataException("Csc managed assembly load observation path already exists.");
            cscLoadHookManifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-load-hook-input/v1",
                hookPath = "csc-load-hook/CircuitWeave.CscAssemblyLoadStartupHookV1.dll",
                hookBytes = cscLoadHookBytes.Length,
                hookSha256 = cscLoadHookSha256,
                outputPath = "csc-managed-assembly-load-observation.json",
                qualification = "DiagnosticOnly"
            });
            buildEnvironment = buildEnvironment
                .SetItem("DOTNET_STARTUP_HOOKS", cscLoadHookStagedPath)
                .SetItem("CW_CSC_LOAD_OBSERVATION_PATH", cscLoadObservationPath);
            buildArgumentList.Add("-p:ReportAnalyzer=true");
        }
        string[] buildArgs = buildArgumentList.ToArray();
            SortedDictionary<string, string> buildRootGlobals = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < buildArgs.Length; i++)
        {
            string argument = buildArgs[i];
            if (argument is "--configuration" or "--framework")
            {
                if (i + 1 >= buildArgs.Length) throw new InvalidDataException("Build argv omitted a value for " + argument);
                string propertyName = argument == "--configuration" ? "Configuration" : "TargetFramework";
                if (!buildRootGlobals.TryAdd(propertyName, buildArgs[++i]))
                    throw new InvalidDataException("Build argv duplicated root global property " + propertyName);
                continue;
            }
            if (!argument.StartsWith("-p:", StringComparison.OrdinalIgnoreCase)) continue;
            int equals = argument.IndexOf('=', 3);
            if (equals <= 3) throw new InvalidDataException("Build argv has malformed property assignment: " + argument);
            string name = argument[3..equals];
            string value = argument[(equals + 1)..];
            if (!buildRootGlobals.TryAdd(name, value))
                throw new InvalidDataException("Build argv duplicated root global property " + name);
        }
        if (buildRootGlobals.GetValueOrDefault("TargetFramework") != "net11.0" ||
            buildRootGlobals.GetValueOrDefault("Configuration") != "Release" ||
            buildRootGlobals.Count < 11)
            throw new InvalidDataException("Could not reconstruct the exact build root globals for the selected TFM/configuration.");
        byte[] buildGlobalPropertiesBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.msbuild-root-global-properties/v1",
            properties = buildRootGlobals.Select(pair => new { name = pair.Key, value = pair.Value }).ToArray()
        });
        if (buildGlobalPropertiesBytes.Length > 64 * 1024)
            throw new InvalidDataException("Build root globals exceeded the observer request bound.");
        string buildGlobalPropertiesSha256 = Convert.ToHexStringLower(SHA256.HashData(buildGlobalPropertiesBytes));
        byte[] buildRequestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.8080-build-request/v1", sourceTreeSha256, requestSha256,
            arguments = buildArgs, globalPropertiesSha256 = buildGlobalPropertiesSha256,
            cscProbeInputsSha256 = cscProbeInputsManifestBytes is null ? null : Convert.ToHexStringLower(SHA256.HashData(cscProbeInputsManifestBytes)),
            cscLoadHookInputSha256 = cscLoadHookManifestBytes is null ? null : Convert.ToHexStringLower(SHA256.HashData(cscLoadHookManifestBytes)),
            cscTargetInputHookSha256 = targetInputHookManifestBytes is null ? null : Convert.ToHexStringLower(SHA256.HashData(targetInputHookManifestBytes)),
            cscProbeTargetSha256, activeProcessLimit = 4, jobMemoryLimitBytes = 1536L << 20,
            network = "AppContainerCapabilityFree"
        });
        if (File.Exists(projectAssets) && File.Exists(Path.Combine(projectObj, "emu8080.Core.csproj.nuget.g.props")) &&
            File.Exists(Path.Combine(projectObj, "emu8080.Core.csproj.nuget.g.targets")))
        {
            string projectSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath)));
            string projectAssetsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets)));
            string nugetPropsPath = Path.Combine(projectObj, "emu8080.Core.csproj.nuget.g.props");
            string nugetTargetsPath = Path.Combine(projectObj, "emu8080.Core.csproj.nuget.g.targets");
            object[] generatedNuGetFiles = [
                new { relativePath = Path.GetRelativePath(root, nugetPropsPath).Replace('\\', '/'),
                    bytes = new FileInfo(nugetPropsPath).Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(nugetPropsPath))) },
                new { relativePath = Path.GetRelativePath(root, nugetTargetsPath).Replace('\\', '/'),
                    bytes = new FileInfo(nugetTargetsPath).Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(nugetTargetsPath))) }
            ];
            string observerGlobalsPath = Path.Combine(restoreProject, "8080-msbuild-root-globals.json");
            string observerRequestPath = Path.Combine(restoreProject, "8080-msbuild-import-observation-request.json");
            string observerOutputPath = Path.Combine(output, "8080-msbuild-import-observation.json");
            File.WriteAllBytes(observerGlobalsPath, buildGlobalPropertiesBytes);
            byte[] observerRequestBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-msbuild-import-observation-request/v1",
                runId = runArtifactsDirectory is null ? "not-artifacted" : Path.GetFileName(runArtifactsDirectory),
                sourceSnapshotRelativePath = Path.GetRelativePath(Directory.GetCurrentDirectory(), sourceSnapshot).Replace('\\', '/'),
                sourceTreeSha256, packageInputSha256, projectSha256, sdkVersion,
                sdkManifestSha256 = stagedSdk.ManifestSha256,
                projectAssetsRelativePath = Path.GetRelativePath(root, projectAssets).Replace('\\', '/'),
                projectAssetsSha256,
                generatedNuGetFiles,
                targetFramework = buildRootGlobals["TargetFramework"],
                configuration = buildRootGlobals["Configuration"],
                buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
                globalPropertiesSha256 = buildGlobalPropertiesSha256,
                globalProperties = buildRootGlobals.Select(pair => new { name = pair.Key, value = pair.Value }).ToArray(),
                requestedOperation = "ProjectCollection.LoadProjectOnly",
                targetsRequested = false,
                buildRequested = false,
                restoreRequested = false,
                cscRequested = false,
                maxResolvedImports = 512,
                maxImportAttempts = 512,
                maxInputBytes = 8 * 1024 * 1024,
                maxTotalInputBytes = 64 * 1024 * 1024,
                maxOutputBytes = 4 * 1024 * 1024,
                closure = "NotEstablished",
                sdkClosureComplete = false
            });
            if (observerRequestBytes.Length > 128 * 1024)
                throw new InvalidDataException("8080 observer request exceeded its byte bound.");
            File.WriteAllBytes(observerRequestPath, observerRequestBytes);
            string fresh8080ObserverRunnerAssembly = Path.Combine(observerRunnerDirectory, "CircuitWeave.WindowsAppContainerHost.Tests.dll");
            WindowsAppContainerProcessHostV1.Result fresh8080ObserverRun = WindowsAppContainerProcessHostV1.Run(
                projectRestoreRequest with
                {
                    Arguments = [fresh8080ObserverRunnerAssembly, "msbuild-import-observer-probe", projectPath,
                        stagedSdkRoot, sdkVersion, observerOutputPath, observerGlobalsPath, observerRequestPath],
                    WorkingDirectory = stagedSdkRoot,
                    ActiveProcessLimit = 1,
                    TimeoutSeconds = 120,
                    JobMemoryLimitBytes = 1536L << 20
                });
            if (fresh8080ObserverRun.Status != "CandidateOnly" || fresh8080ObserverRun.ExitCode != 0 || fresh8080ObserverRun.TimedOut ||
                !fresh8080ObserverRun.AppContainerProfileDeleted || !fresh8080ObserverRun.JobClosed || !fresh8080ObserverRun.AclsRestored ||
                !File.Exists(observerOutputPath))
                throw new InvalidOperationException("Fresh 8080 ProjectCollection observer refused or failed; target build was not launched. " +
                    JsonSerializer.Serialize(fresh8080ObserverRun));
            byte[] fresh8080ObserverOutputBytes = File.ReadAllBytes(observerOutputPath);
            if (fresh8080ObserverOutputBytes.Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Fresh 8080 ProjectCollection observation exceeded its output bound.");
            using (JsonDocument observedProject = JsonDocument.Parse(fresh8080ObserverOutputBytes))
            {
                JsonElement observed = observedProject.RootElement;
                JsonElement evaluatedNodes = observed.GetProperty("evaluatedProjectNodes");
                if (observed.GetProperty("scope").GetString() != "ResolvedEdgesOnly" ||
                    observed.GetProperty("evaluationCoverage").GetString() != "LoadedRootOnly" ||
                    evaluatedNodes.GetArrayLength() != 1 ||
                    evaluatedNodes[0].GetProperty("projectRelativePath").GetString() != Path.GetRelativePath(root, projectPath).Replace('\\', '/') ||
                    evaluatedNodes[0].GetProperty("targetFramework").GetString() != "net11.0" ||
                    evaluatedNodes[0].GetProperty("configuration").GetString() != "Release" ||
                    evaluatedNodes[0].GetProperty("globalProperties").GetArrayLength() != buildRootGlobals.Count ||
                    evaluatedNodes[0].GetProperty("itemInventoryCoverage").GetString() != "EvaluatedItemsOnlyNoCscOrTargetExecution" ||
                    observed.GetProperty("unobservedEvaluationFacts").GetArrayLength() < 4 ||
                    observed.GetProperty("sdkClosure").GetString() != "NotEstablished" ||
                    observed.GetProperty("sdkClosureComplete").GetBoolean() ||
                    observed.GetProperty("observationRequestSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(observerRequestBytes)) ||
                    observed.GetProperty("sourceTreeSha256").GetString() != sourceTreeSha256 ||
                    observed.GetProperty("packageInputSha256").GetString() != packageInputSha256 ||
                    observed.GetProperty("projectSha256").GetString() != projectSha256 ||
                    observed.GetProperty("sdkManifestSha256").GetString() != stagedSdk.ManifestSha256 ||
                    observed.GetProperty("projectAssetsSha256").GetString() != projectAssetsSha256 ||
                    observed.GetProperty("buildRequestSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)) ||
                    observed.GetProperty("effectiveTargetFramework").GetString() != "net11.0" ||
                    observed.GetProperty("effectiveConfiguration").GetString() != "Release" ||
                    observed.GetProperty("resolvedImportCount").GetInt32() is < 1 or > 512 ||
                    observed.GetProperty("globalProperties").GetArrayLength() != buildRootGlobals.Count ||
                    !observed.GetProperty("resolvedImports").EnumerateArray().Any(row =>
                        row.GetProperty("importedRelativePath").GetString() == Path.GetRelativePath(root, nugetPropsPath).Replace('\\', '/')))
                    throw new InvalidDataException("Fresh 8080 ProjectCollection receipt failed root-global, assets, import or closure binding.");
                string[] observedGlobals = observed.GetProperty("globalProperties").EnumerateArray()
                    .Select(pair => pair.GetProperty("name").GetString() + "=" + pair.GetProperty("value").GetString())
                    .ToArray();
                string[] expectedGlobals = buildRootGlobals.Select(pair => pair.Key + "=" + pair.Value).ToArray();
                if (!observedGlobals.SequenceEqual(expectedGlobals, StringComparer.Ordinal))
                    throw new InvalidDataException("ProjectCollection observer did not echo the exact sorted build root global properties.");
            }
            byte[] observerHostReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-msbuild-import-observation-host-receipt/v1",
                status = "CandidateOnly",
                requestSha256 = Convert.ToHexStringLower(SHA256.HashData(observerRequestBytes)),
                responseBytes = fresh8080ObserverOutputBytes.Length,
                responseSha256 = Convert.ToHexStringLower(SHA256.HashData(fresh8080ObserverOutputBytes)),
                sourceTreeSha256, packageInputSha256, projectSha256,
                sdkManifestSha256 = stagedSdk.ManifestSha256,
                projectAssetsSha256,
                buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
                globalPropertiesSha256 = buildGlobalPropertiesSha256,
                fresh8080ObserverRun.ExitCode, fresh8080ObserverRun.TimedOut,
                fresh8080ObserverRun.Isolation, fresh8080ObserverRun.Execution, fresh8080ObserverRun.Admission,
                fresh8080ObserverRun.AppContainerProfileDeleted, fresh8080ObserverRun.JobClosed, fresh8080ObserverRun.AclsRestored,
                closure = "NotEstablished", sdkClosureComplete = false
            });
            if (runArtifactsDirectory is not null)
            {
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-msbuild-root-globals.json"), buildGlobalPropertiesBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-msbuild-import-observation-request.json"), observerRequestBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-msbuild-import-observation.json"), fresh8080ObserverOutputBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-msbuild-import-observation-host-receipt.json"), observerHostReceiptBytes);
            }
            Console.WriteLine("APP_CONTAINER_8080_PROJECTCOLLECTION_OBSERVER " + Encoding.UTF8.GetString(observerHostReceiptBytes));
            if (Environment.GetEnvironmentVariable("CW_8080_OBSERVER_ONLY") == "1")
            {
                string evidenceDirectory = Path.Combine(Directory.GetCurrentDirectory(), "TempEnv",
                    "8080-evaluated-items-observer-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture));
                Directory.CreateDirectory(evidenceDirectory);
                File.WriteAllBytes(Path.Combine(evidenceDirectory, "8080-msbuild-root-globals.json"), buildGlobalPropertiesBytes);
                File.WriteAllBytes(Path.Combine(evidenceDirectory, "8080-msbuild-import-observation-request.json"), observerRequestBytes);
                File.WriteAllBytes(Path.Combine(evidenceDirectory, "8080-msbuild-import-observation.json"), fresh8080ObserverOutputBytes);
                File.WriteAllBytes(Path.Combine(evidenceDirectory, "8080-msbuild-import-observation-host-receipt.json"), observerHostReceiptBytes);
                if (File.Exists(projectLog))
                {
                    byte[] restoreLogBytes = File.ReadAllBytes(projectLog);
                    if (restoreLogBytes.Length > 2 * 1024 * 1024)
                        restoreLogBytes = restoreLogBytes[(restoreLogBytes.Length - (2 * 1024 * 1024))..];
                    File.WriteAllBytes(Path.Combine(evidenceDirectory, "8080-offline-restore.log"), restoreLogBytes);
                }
                Console.WriteLine("APP_CONTAINER_8080_OBSERVER_ONLY_EVIDENCE " + evidenceDirectory);
                return 0;
            }
        }
        else
        {
            throw new InvalidDataException("Fresh 8080 ProjectCollection observer requires project.assets.json and both generated NuGet props/targets; target build was not launched.");
        }
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build-request.json"), buildRequestBytes);
            if (cscProbeInputsManifestBytes is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-launch-probe-inputs.json"), cscProbeInputsManifestBytes);
            if (targetInputHookManifestBytes is not null)
            {
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-target-input-hook-input.json"), targetInputHookManifestBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-target-input-capture-hook", "CscTargetInputCapture.targets"), targetInputHookBytes!);
            }
            if (cscLoadHookManifestBytes is not null)
            {
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-load-hook-input.json"), cscLoadHookManifestBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-load-observer",
                    "CircuitWeave.CscAssemblyLoadStartupHookV1.dll"), cscLoadHookBytes!);
            }
        }
        ImmutableArray<WindowsAppContainerProcessHostV1.DirectoryGrant> buildReadRoots = projectRestoreRequest.ReadRoots;
        if (cscLoadHookStagedPath is not null)
            buildReadRoots = buildReadRoots.Add(new WindowsAppContainerProcessHostV1.DirectoryGrant(
                Path.GetDirectoryName(cscLoadHookStagedPath)!));
        WindowsAppContainerProcessHostV1.Result buildRun = WindowsAppContainerProcessHostV1.Run(
            projectRestoreRequest with
            {
                Arguments = buildArgs.ToImmutableArray(), Environment = buildEnvironment,
                ReadRoots = buildReadRoots, ActiveProcessLimit = 4
            });
        if (buildRun.Status == "CandidateOnly" && buildRun.ExitCode == 0)
            EnsureSnapshotFilesUnchanged(sourceSnapshot, sandboxSource, "after build");
        if (runArtifactsDirectory is not null && File.Exists(buildLog))
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build.log"), File.ReadAllBytes(buildLog));
        if (File.Exists(buildLog)) PersistArtifact("CW_8080_BUILD_LOG_DEST", File.ReadAllBytes(buildLog));
        if (!File.Exists(buildLog))
        {
            byte[] launchRefusal = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-build-launch-refusal/v1",
                buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
                buildRun.Status, buildRun.ExitCode, buildRun.TimedOut, buildRun.Isolation, buildRun.Execution,
                buildRun.Admission, buildRun.Diagnostics,
                expectedBuildLog = "8080-build.log"
            });
            if (runArtifactsDirectory is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build-launch-refusal.json"), launchRefusal);
            throw new InvalidOperationException("Isolated 8080 build did not create its diagnostic log: " +
                Encoding.UTF8.GetString(launchRefusal));
        }
        string builtAssembly = Path.Combine(buildOutput, "Release", "net" + Environment.Version.Major + ".0", "emu8080.Core.dll");
        if (File.Exists(builtAssembly)) PersistArtifact("CW_8080_ASSEMBLY_DEST", File.ReadAllBytes(builtAssembly));
        if (File.Exists(builtAssembly) && runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "emu8080.Core.dll"), File.ReadAllBytes(builtAssembly));
        string[] generatedFiles = [];
        (string path, long bytes, string sha256)[] generatedRows = [];
        string generatedCaptureEvidenceStatus = "NotEstablished";
        string? generatedCaptureRefusal = null;
        string? generatedCaptureReceiptArtifact = null;
        string? generatedCaptureReceiptSha256 = null;
        string? generatedCaptureAttemptReceiptArtifact = null;
        string? generatedCaptureAttemptReceiptSha256 = null;
        long generatedOutputBytes = 0;
        string generatedManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            generatedRows.Select(row => new { row.path, row.bytes, row.sha256 }))));
        string? generatedDestination = Get8080DirectoryDestination("CW_8080_GENERATED_DEST", "generated");
        string cscToolToken = cscProbeDirectory is null ? "csc.exe" : "CscLaunchProbe.exe";
        string cscInvocationLine = File.ReadLines(buildLog).FirstOrDefault(line =>
            line.Contains(cscToolToken + " /noconfig", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The diagnostic build log did not contain the actual Csc tool command line.");
        string cscCommandLine = cscInvocationLine[cscInvocationLine.IndexOf(cscToolToken + " /noconfig", StringComparison.OrdinalIgnoreCase)..];
        cscCommandLine = Regex.Replace(cscCommandLine, @" \([^\r\n]*TaskId:\d+\)$", string.Empty, RegexOptions.CultureInvariant);
        byte[] cscCommandBytes = Encoding.UTF8.GetBytes(cscCommandLine);
        string cscCommandSha256 = Convert.ToHexStringLower(SHA256.HashData(cscCommandBytes));
        string[] wrapperArgv = Native.CommandLineToArgv(cscCommandLine);
        string[] cscArgv = wrapperArgv;
        byte[]? cscProbeObservationBytes = null;
        string? cscProbeObservationSha256 = null;
        if (cscProbeDirectory is not null)
        {
            if (wrapperArgv.Length < 2 || !Path.GetFileName(wrapperArgv[0]).Equals("CscLaunchProbe.exe", StringComparison.OrdinalIgnoreCase) ||
                !wrapperArgv[1].Equals("/noconfig", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Diagnostic Csc line did not retain the expected launch-probe tool prefix.");
            string probeLogDirectory = Path.Combine(output, "csc-launch-logs");
            string probeResponseDirectory = Path.Combine(output, "csc-launch-responses");
            string[] probeLogs = Directory.GetFiles(probeLogDirectory, "csc-launch-*.jsonl", SearchOption.TopDirectoryOnly);
            string[] responseCopies = Directory.GetFiles(probeResponseDirectory, "csc-launch-*.rsp", SearchOption.TopDirectoryOnly);
            if (probeLogs.Length != 1 || responseCopies.Length != 1)
                throw new InvalidDataException("Instrumented 8080 build did not produce exactly one Csc probe log and response snapshot.");
            string copiedLogName = "csc-launch-observation.jsonl";
            string copiedResponseName = "csc-launch-response.rsp";
            byte[] probeLogBytes = File.ReadAllBytes(probeLogs[0]);
            byte[] responseBytes = File.ReadAllBytes(responseCopies[0]);
            if (runArtifactsDirectory is not null)
            {
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, copiedLogName), probeLogBytes);
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, copiedResponseName), responseBytes);
            }
            JsonElement[] probeRows = File.ReadLines(probeLogs[0]).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray();
            if (probeRows.Length != 3 || probeRows[0].GetProperty("record").GetString() != "launch" ||
                probeRows[1].GetProperty("record").GetString() != "response-snapshot" ||
                probeRows[2].GetProperty("record").GetString() != "result" ||
                !probeRows[0].GetProperty("targetPathPinMatched").GetBoolean() ||
                !probeRows[0].GetProperty("targetHashPinMatched").GetBoolean() ||
                probeRows[0].GetProperty("targetExecutableSha256").GetString() != cscProbeTargetSha256 ||
                !probeRows[2].GetProperty("childStarted").GetBoolean() ||
                probeRows[2].GetProperty("childExitCode").GetInt32() != 0 ||
                !probeRows[1].GetProperty("sourceHeldReadOnlyUntilChildExit").GetBoolean())
                throw new InvalidDataException("Csc launch probe did not prove a pinned child launch with held response bytes and successful exit.");
            string[] observedWrapperArgs = probeRows[0].GetProperty("arguments").EnumerateArray()
                .Select(argument => argument.GetString() ?? string.Empty).ToArray();
            if (observedWrapperArgs.Length != 2 || !observedWrapperArgs[0].Equals("/noconfig", StringComparison.OrdinalIgnoreCase) ||
                !observedWrapperArgs[1].StartsWith('@'))
                throw new InvalidDataException("Csc launch probe did not receive exactly one bounded response-file argument.");
            if (responseBytes.Length != probeRows[1].GetProperty("responseBytes").GetInt64() ||
                Convert.ToHexStringLower(SHA256.HashData(responseBytes)) != probeRows[1].GetProperty("responseSha256").GetString())
                throw new InvalidDataException("Copied Csc response bytes differ from the launch probe pin.");
            if (captureSameRunTargetInputs)
            {
                JsonElement resultRow = probeRows[2];
                if (!resultRow.TryGetProperty("targetInputCaptureStatus", out JsonElement targetStatus) ||
                    targetStatus.GetString() != "Captured" ||
                    !resultRow.TryGetProperty("targetInputCaptureReceipt", out JsonElement targetReceipt) ||
                    string.IsNullOrWhiteSpace(targetReceipt.GetString()))
                    throw new InvalidDataException("Same-run target-input capture was requested but the Csc probe did not return a captured receipt.");
                targetInputExternalReceiptPath = Path.GetFullPath(targetReceipt.GetString()!);
                EnsureNoReparsePath(targetInputExternalReceiptPath);
                if (!File.Exists(targetInputExternalReceiptPath))
                    throw new FileNotFoundException("Csc probe target-input receipt is missing.", targetInputExternalReceiptPath);
            }
            cscLoadChildPid = probeRows[2].GetProperty("childPid").GetInt32();
            cscLoadResponseSha256 = probeRows[1].GetProperty("responseSha256").GetString();
            string responseText = new UTF8Encoding(false, true).GetString(responseBytes);
            if (responseText.Length > 0 && responseText[0] == '\uFEFF') responseText = responseText[1..];
            string[] responseArgv = Native.CommandLineToArgv(responseText);
            if (responseArgv.Length == 0 || responseArgv.Any(argument => argument.StartsWith('@')))
                throw new InvalidDataException("Captured Csc response file is empty or contains an unsupported nested response file.");
            string[] expandedObservedArgs = [observedWrapperArgs[0], .. responseArgv];
            if (!expandedObservedArgs.SequenceEqual(wrapperArgv.Skip(1), StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Csc diagnostic expansion differs from the launch-probe response bytes.");
            cscArgv = [cscProbeTargetPath!, .. expandedObservedArgs];
            try
            {
                JsonElement launchRow = probeRows[0];
                JsonElement resultRow = probeRows[2];
                string[] receiptPaths = Directory.Exists(generatedCaptureDirectory)
                    ? Directory.GetFiles(generatedCaptureDirectory, "*.receipt.json", SearchOption.TopDirectoryOnly)
                    : [];
                if (!resultRow.TryGetProperty("generatedOutputCaptureStatus", out JsonElement captureStatusElement) ||
                    captureStatusElement.GetString() != "Captured" || receiptPaths.Length != 1 ||
                    !resultRow.TryGetProperty("generatedOutputReceipt", out JsonElement receiptPathElement) ||
                    string.IsNullOrWhiteSpace(receiptPathElement.GetString()))
                    throw new InvalidDataException("Csc probe did not report Captured with exactly one generated-output receipt.");
                string externalReceiptPath = Path.GetFullPath(receiptPathElement.GetString()!);
                if (!Path.GetFullPath(receiptPaths[0]).Equals(externalReceiptPath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Probe result receipt path does not match the unique external receipt.");
                EnsureNoReparsePath(externalReceiptPath);
                byte[] externalReceiptBytes = File.ReadAllBytes(externalReceiptPath);
                if (externalReceiptBytes.Length is < 2 or > 4 * 1024 * 1024)
                    throw new InvalidDataException("Generated-output receipt is empty or oversized.");
                string externalReceiptSha256 = Convert.ToHexStringLower(SHA256.HashData(externalReceiptBytes));
                GeneratedOutputCaptureReceiptFixtures.Validate(externalReceiptBytes, "Captured",
                    launchRow.GetProperty("probePid").GetInt32(), resultRow.GetProperty("childPid").GetInt32(),
                    resultRow.GetProperty("childExitCode").GetInt32(), cscProbeTargetPath!, cscProbeTargetSha256!,
                    observedWrapperArgs, probeRows[1].GetProperty("responseSha256").GetString()!,
                    generatedOutput, generatedCaptureDirectory);
                string attemptedReceiptPath = Path.Combine(runArtifactsDirectory ?? throw new InvalidDataException(
                    "Run artifacts directory is required to preserve the external generated-output receipt."),
                    "csc-generated-output-capture-external.receipt.json");
                PersistArtifactTo(attemptedReceiptPath, externalReceiptBytes);
                byte[] attemptedReceiptBytes = File.ReadAllBytes(attemptedReceiptPath);
                if (!attemptedReceiptBytes.AsSpan().SequenceEqual(externalReceiptBytes) ||
                    Convert.ToHexStringLower(SHA256.HashData(attemptedReceiptBytes)) != externalReceiptSha256)
                    throw new InvalidDataException("Copied external generated-output receipt differs from its source bytes.");
                generatedCaptureAttemptReceiptArtifact = "csc-generated-output-capture-external.receipt.json";
                generatedCaptureAttemptReceiptSha256 = externalReceiptSha256;
                using JsonDocument captureReceipt = JsonDocument.Parse(externalReceiptBytes, new JsonDocumentOptions { MaxDepth = 16 });
                JsonElement captureRoot = captureReceipt.RootElement;
                string captureDirectoryFromReceipt = Path.GetFullPath(captureRoot.GetProperty("captureDirectory").GetString() ?? string.Empty);
                string[] receiptArguments = captureRoot.GetProperty("arguments").EnumerateArray()
                    .Select(argument => argument.GetString() ?? string.Empty).ToArray();
                string[] capturedArgumentBytes = JsonSerializer.Deserialize<string[]>(JsonSerializer.SerializeToUtf8Bytes(receiptArguments)) ?? [];
                string receiptCaptureBase = Path.GetFullPath(generatedCaptureDirectory) + Path.DirectorySeparatorChar;
                if (captureRoot.GetProperty("schema").GetString() != "hybridcpu.csc-generated-output-capture/v1" ||
                    captureRoot.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                    captureRoot.GetProperty("admission").GetString() != "NotAdmitted" ||
                    captureRoot.GetProperty("probePid").GetInt32() != launchRow.GetProperty("probePid").GetInt32() ||
                    captureRoot.GetProperty("childPid").GetInt32() != resultRow.GetProperty("childPid").GetInt32() ||
                    captureRoot.GetProperty("childExitCode").GetInt32() != resultRow.GetProperty("childExitCode").GetInt32() ||
                    captureRoot.GetProperty("childExitCode").GetInt32() != 0 ||
                    !Path.GetFullPath(captureRoot.GetProperty("executablePath").GetString() ?? string.Empty)
                        .Equals(Path.GetFullPath(cscProbeTargetPath!), StringComparison.OrdinalIgnoreCase) ||
                    captureRoot.GetProperty("executableSha256").GetString() != cscProbeTargetSha256 ||
                    !capturedArgumentBytes.SequenceEqual(observedWrapperArgs, StringComparer.Ordinal) ||
                    captureRoot.GetProperty("argvSha256").GetString() != Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(capturedArgumentBytes))) ||
                    captureRoot.GetProperty("responseSha256").GetString() != probeRows[1].GetProperty("responseSha256").GetString() ||
                    !Path.GetFullPath(captureRoot.GetProperty("generatedFilesOutRoot").GetString() ?? string.Empty)
                        .Equals(Path.GetFullPath(generatedOutput), StringComparison.OrdinalIgnoreCase) ||
                    !captureDirectoryFromReceipt.StartsWith(receiptCaptureBase, StringComparison.OrdinalIgnoreCase) ||
                    !Directory.Exists(captureDirectoryFromReceipt))
                    throw new InvalidDataException("Generated-output receipt does not join the exact pinned Csc launch and response.");
                EnsureNoReparsePath(captureDirectoryFromReceipt);
                JsonElement[] captureFileRows = captureRoot.GetProperty("files").EnumerateArray().ToArray();
                    List<(string path, long bytes, string sha256)> acceptedRows = new List<(string path, long bytes, string sha256)>();
                    HashSet<string> acceptedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long acceptedBytes = 0;
                string persistedCaptureRoot = Path.Combine(runArtifactsDirectory ?? throw new InvalidDataException(
                    "Run artifacts directory is required to preserve generated-output receipt evidence."), "csc-generated-output");
                foreach (JsonElement row in captureFileRows)
                {
                    string relative = row.GetProperty("path").GetString() ?? string.Empty;
                    if (Path.IsPathRooted(relative) || relative.Split(['/', '\\']).Any(part => part is "" or "." or "..") ||
                        !acceptedPaths.Add(relative))
                        throw new InvalidDataException("Generated-output receipt contains an unsafe or duplicate file path.");
                    long bytes = row.GetProperty("bytes").GetInt64();
                    string sha256 = row.GetProperty("sha256").GetString() ?? string.Empty;
                    string capturedPath = Path.GetFullPath(row.GetProperty("capturedPath").GetString() ?? string.Empty);
                    string expectedCapturedPath = Path.GetFullPath(Path.Combine(captureDirectoryFromReceipt,
                        relative.Replace('/', Path.DirectorySeparatorChar)));
                    if (!capturedPath.Equals(expectedCapturedPath, StringComparison.OrdinalIgnoreCase) ||
                        !IsPathUnder(capturedPath, captureDirectoryFromReceipt) || !File.Exists(capturedPath))
                        throw new InvalidDataException("Generated-output receipt captured path does not match its inventory row.");
                    EnsureNoReparsePath(capturedPath);
                    byte[] capturedBytes = File.ReadAllBytes(capturedPath);
                    if (capturedBytes.LongLength != bytes || Convert.ToHexStringLower(SHA256.HashData(capturedBytes)) != sha256)
                        throw new InvalidDataException("Staged generated-output bytes differ from receipt pins.");
                    acceptedBytes = checked(acceptedBytes + bytes);
                    if (bytes < 0 || bytes > 16 * 1024 * 1024 || acceptedBytes > 64 * 1024 * 1024)
                        throw new InvalidDataException("Generated-output receipt exceeds the bounded file or tree budget.");
                    string persistedPath = Path.Combine(persistedCaptureRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                    PersistArtifactTo(persistedPath, capturedBytes);
                    byte[] persistedBytes = File.ReadAllBytes(persistedPath);
                    if (persistedBytes.LongLength != bytes || Convert.ToHexStringLower(SHA256.HashData(persistedBytes)) != sha256)
                        throw new InvalidDataException("Persisted generated-output bytes differ from the staged receipt pins.");
                    acceptedRows.Add((relative, bytes, sha256));
                }
                string[] stagedFiles = Directory.GetFiles(captureDirectoryFromReceipt, "*", SearchOption.AllDirectories)
                    .Order(StringComparer.OrdinalIgnoreCase).ToArray();
                if (stagedFiles.Length != acceptedRows.Count || acceptedRows.Any(row =>
                        !File.Exists(Path.Combine(captureDirectoryFromReceipt, row.path.Replace('/', Path.DirectorySeparatorChar)))) ||
                    !File.ReadAllBytes(externalReceiptPath).AsSpan().SequenceEqual(externalReceiptBytes))
                    throw new InvalidDataException("Generated-output staged inventory or external receipt changed during verification.");
                string persistedReceiptPath = Path.Combine(runArtifactsDirectory, "csc-generated-output-capture.receipt.json");
                PersistArtifactTo(persistedReceiptPath, externalReceiptBytes);
                byte[] persistedReceiptBytes = File.ReadAllBytes(persistedReceiptPath);
                if (Convert.ToHexStringLower(SHA256.HashData(persistedReceiptBytes)) != externalReceiptSha256 ||
                    !persistedReceiptBytes.AsSpan().SequenceEqual(externalReceiptBytes))
                    throw new InvalidDataException("Persisted generated-output receipt differs from the external receipt bytes.");
                generatedRows = acceptedRows.ToArray();
                generatedFiles = generatedRows.Select(row => Path.Combine(persistedCaptureRoot,
                    row.path.Replace('/', Path.DirectorySeparatorChar))).ToArray();
                generatedOutputBytes = acceptedBytes;
                generatedCaptureEvidenceStatus = "DiagnosticOnly/NotAdmitted";
                generatedCaptureReceiptArtifact = "csc-generated-output-capture.receipt.json";
                generatedCaptureReceiptSha256 = externalReceiptSha256;
                generatedManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    generatedRows.Select(row => new { row.path, row.bytes, row.sha256 }))));
                if (!string.IsNullOrWhiteSpace(generatedDestination))
                    foreach ((string path, long bytes, string sha256) row in generatedRows)
                        PersistArtifactTo(Path.Combine(generatedDestination, row.path.Replace('/', Path.DirectorySeparatorChar)),
                            File.ReadAllBytes(Path.Combine(persistedCaptureRoot, row.path.Replace('/', Path.DirectorySeparatorChar))));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or JsonException or FormatException or OverflowException or InvalidOperationException or
                KeyNotFoundException or NotSupportedException)
            {
                generatedCaptureRefusal = ex.GetType().Name + ": " + ex.Message;
                generatedCaptureEvidenceStatus = "NotEstablished";
                generatedFiles = [];
                generatedRows = [];
                generatedOutputBytes = 0;
                generatedManifestSha256 = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                    generatedRows.Select(row => new { row.path, row.bytes, row.sha256 }))));
            }
            cscProbeObservationBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-launch-observation/v1",
                status = "PinnedLaunchObserved",
                evidenceLimit = "This proves the pinned compiler child launch and stable response-file bytes, not Csc consumption, source reads or complete process history.",
                targetPath = $"staged-sdk/sdk/{sdkVersion}/Roslyn/bincore/csc.exe",
                targetSha256 = cscProbeTargetSha256,
                argumentsMatchDiagnosticTask = true,
                childExitCode = 0,
                observationLog = new { path = copiedLogName, sha256 = Convert.ToHexStringLower(SHA256.HashData(probeLogBytes)), bytes = probeLogBytes.Length },
                response = new { path = copiedResponseName, sha256 = Convert.ToHexStringLower(SHA256.HashData(responseBytes)), bytes = responseBytes.Length },
                cscProcessObservation = "NotRun"
            });
            cscProbeObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(cscProbeObservationBytes));
        }
        if (cscLoadObservationPath is not null)
        {
            if (cscLoadChildPid is null || !File.Exists(cscLoadObservationPath))
                throw new InvalidDataException("Pinned Csc child completed without its requested startup-hook observation.");
            cscManagedAssemblyObservationBytes = File.ReadAllBytes(cscLoadObservationPath);
            if (cscManagedAssemblyObservationBytes.Length is < 1 or > 4 * 1024 * 1024)
                throw new InvalidDataException("Csc managed assembly load observation is missing, empty or oversized.");
            using JsonDocument loadObservation = JsonDocument.Parse(cscManagedAssemblyObservationBytes,
                new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement loadRoot = loadObservation.RootElement;
            JsonElement terminal = loadRoot.GetProperty("terminal");
            string processPath = loadRoot.GetProperty("processPath").GetString() ?? string.Empty;
            string childCommandLine = loadRoot.GetProperty("commandLine").GetString() ?? string.Empty;
            JsonElement[] assemblyRows = loadRoot.GetProperty("assemblies").EnumerateArray().ToArray();
            if (loadRoot.GetProperty("schema").GetString() is not ("circuitweave.csc-managed-assembly-load-observation/v1" or
                    "circuitweave.csc-managed-assembly-load-observation/v2" or
                    "circuitweave.csc-managed-assembly-load-observation/v3") ||
                loadRoot.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                loadRoot.GetProperty("truncated").GetBoolean() ||
                loadRoot.GetProperty("assemblyCount").GetInt32() != assemblyRows.Length ||
                loadRoot.GetProperty("processId").GetInt32() != cscLoadChildPid.Value ||
                !Path.GetFileName(processPath).Equals("csc.exe", StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFullPath(processPath).Equals(Path.GetFullPath(cscProbeTargetPath!), StringComparison.OrdinalIgnoreCase) ||
                !childCommandLine.Contains("/noconfig", StringComparison.OrdinalIgnoreCase) ||
                terminal.GetProperty("event").GetString() != "ProcessExit" ||
                terminal.GetProperty("environmentExitCodeAtEvent").GetInt32() != 0)
                throw new InvalidDataException("Csc startup-hook observation did not join the pinned successful child process.");
            cscManagedAssemblyObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(cscManagedAssemblyObservationBytes));
        }
        if (cscProbeObservationBytes is not null)
        {
            if (cscManagedAssemblyObservationBytes is not null)
            {
                using JsonDocument launchObservation = JsonDocument.Parse(cscProbeObservationBytes);
                JsonElement launchRoot = launchObservation.RootElement;
                cscProbeObservationBytes = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = launchRoot.GetProperty("schema").GetString(),
                    status = launchRoot.GetProperty("status").GetString(),
                    evidenceLimit = launchRoot.GetProperty("evidenceLimit").GetString(),
                    targetPath = launchRoot.GetProperty("targetPath").GetString(),
                    targetSha256 = launchRoot.GetProperty("targetSha256").GetString(),
                    argumentsMatchDiagnosticTask = launchRoot.GetProperty("argumentsMatchDiagnosticTask").GetBoolean(),
                    childExitCode = launchRoot.GetProperty("childExitCode").GetInt32(),
                    observationLog = launchRoot.GetProperty("observationLog").Clone(),
                    response = launchRoot.GetProperty("response").Clone(),
                    cscProcessObservation = "DiagnosticOnlyManagedAssemblyLoadsObserved",
                    managedAssemblyLoadObservation = new
                    {
                        path = "csc-managed-assembly-load-observation.json",
                        sha256 = cscManagedAssemblyObservationSha256,
                        bytes = cscManagedAssemblyObservationBytes.Length,
                        processId = cscLoadChildPid
                    }
                });
                cscProbeObservationSha256 = Convert.ToHexStringLower(SHA256.HashData(cscProbeObservationBytes));
            }
            if (runArtifactsDirectory is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-launch-observation.json"), cscProbeObservationBytes);
        }
        if (cscManagedAssemblyObservationBytes is not null && runArtifactsDirectory is not null)
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-managed-assembly-load-observation.json"),
                cscManagedAssemblyObservationBytes);
        if (cscArgv.Length < 2 || !Path.GetFileName(cscArgv[0]).Equals("csc.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured inputs did not resolve to the pinned Csc compiler argv.");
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
            qualification = "DiagnosticOnly",
            admission = "NotAdmitted",
            buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
            buildLogSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(buildLog))),
            buildLogArtifact = "8080-build.log",
            cscCommandSha256, cscArgvSha256,
            emitCompilerGeneratedFiles = true,
            outputDirectory = "8080-build-output/generated",
            status = generatedCaptureEvidenceStatus,
            evidenceRefusal = generatedCaptureRefusal,
            captureReceipt = generatedCaptureReceiptArtifact is null ? null : new
            {
                path = generatedCaptureReceiptArtifact,
                sha256 = generatedCaptureReceiptSha256,
                qualification = "DiagnosticOnly",
                admission = "NotAdmitted"
            },
            attemptedReceipt = generatedCaptureAttemptReceiptArtifact is null ? null : new
            {
                path = generatedCaptureAttemptReceiptArtifact,
                sha256 = generatedCaptureAttemptReceiptSha256
            },
            generatorCallbackObservation = "NotEstablished",
            acceptedZeroOutput = "NotEstablished",
            fileCount = generatedFiles.Length,
            totalBytes = generatedOutputBytes,
            generatedManifestSha256 = generatedManifestSha256,
            files = generatedRows.Select(row => new { row.path, row.bytes, row.sha256 })
        });
        PersistArtifact("CW_8080_GENERATOR_OBSERVATION_DEST", generatorObservationBytes);
        string cscInputsDestination = Get8080DirectoryDestination("CW_8080_CSC_INPUTS_DEST", "csc-inputs") ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(cscInputsDestination))
            PersistArtifactTo(Path.Combine(cscInputsDestination, "csc-command-line.txt"), cscCommandBytes);
            List<(string Path, byte[] Bytes, string Sha256)> sourceInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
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
            Dictionary<string, CscOfflineRestoreClosureStagerV1.FilePin> sdkPinByStagePath = sdkPins.ToDictionary(pin => pin.StageRelativePath, StringComparer.OrdinalIgnoreCase);
            List<(string Path, byte[] Bytes, string Sha256)> metadataInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
        foreach (string? referenceArgument in cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/reference:")))
        {
            if (referenceArgument is null) continue;
            string referencePath = Path.GetFullPath(referenceArgument);
            if (!IsPathUnder(referencePath, stagedSdkRoot))
                throw new InvalidDataException("Csc metadata reference is outside the frozen SDK closure: " + referencePath);
            string stageRelativePath = Path.GetRelativePath(stagedSdkRoot, referencePath).Replace('\\', '/');
            if (!sdkPinByStagePath.TryGetValue(stageRelativePath, out CscOfflineRestoreClosureStagerV1.FilePin? metadataPin))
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
            List<(string Path, byte[] Bytes, string Sha256)> analyzerInputRows = new List<(string Path, byte[] Bytes, string Sha256)>();
        foreach (string? analyzerArgument in cscArgv.Skip(1).Select(argument => GetOptionValue(argument, "/analyzer:")))
        {
            if (analyzerArgument is null) continue;
            string analyzerPath = Path.GetFullPath(analyzerArgument);
            if (!IsPathUnder(analyzerPath, stagedSdkRoot))
                throw new InvalidDataException("Csc analyzer is outside the frozen SDK closure: " + analyzerPath);
            string stageRelativePath = Path.GetRelativePath(stagedSdkRoot, analyzerPath).Replace('\\', '/');
            if (!sdkPinByStagePath.TryGetValue(stageRelativePath, out CscOfflineRestoreClosureStagerV1.FilePin? analyzerPin))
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
        if (cscManagedAssemblyObservationBytes is not null)
        {
            using JsonDocument loadObservation = JsonDocument.Parse(cscManagedAssemblyObservationBytes,
                new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement[] loadedRows = loadObservation.RootElement.GetProperty("assemblies").EnumerateArray().ToArray();
            string[] expectedAnalyzerHashes = analyzerInputRows.Select(row => row.Sha256)
                .Distinct(StringComparer.Ordinal).ToArray();
            string[] loadedFileHashes = loadedRows
                .Where(row => row.GetProperty("fileCaptureStatus").GetString() == "FileBytesHashed")
                .Select(row => row.GetProperty("fileSha256").GetString() ?? string.Empty)
                .Where(hash => hash.Length == 64).Distinct(StringComparer.Ordinal).ToArray();
            string[] missingAnalyzerHashes = expectedAnalyzerHashes
                .Except(loadedFileHashes, StringComparer.Ordinal).ToArray();
            if (missingAnalyzerHashes.Length != 0)
                throw new InvalidDataException("Csc load observation did not hash every exact analyzer image supplied on the captured Csc command line: " +
                    string.Join(",", missingAnalyzerHashes));
            loadedCscAnalyzerImageCount = expectedAnalyzerHashes.Length;
            cscRuntimeLoadJoinBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-runtime-load-join/v1",
                qualification = "DiagnosticOnly",
                status = "CapturedAnalyzerImagesObservedInPinnedCscChild",
                limitation = "AssemblyLoad and on-disk Assembly.Location hashes do not attest mapped bytes, prove generator callbacks, or authenticate the observer output.",
                buildRequestSha256 = Convert.ToHexStringLower(SHA256.HashData(buildRequestBytes)),
                cscCommandSha256,
                cscToolSha256 = cscProbeTargetSha256,
                cscChildPid = cscLoadChildPid,
                responseSha256 = cscLoadResponseSha256,
                observationSha256 = cscManagedAssemblyObservationSha256,
                observationArtifact = "csc-managed-assembly-load-observation.json",
                cscAnalyzerInputCount = expectedAnalyzerHashes.Length,
                cscAnalyzerInputSha256s = expectedAnalyzerHashes.Order(StringComparer.Ordinal).ToArray(),
                observedAnalyzerInputCount = expectedAnalyzerHashes.Length,
                observedAnalyzerInputSha256s = expectedAnalyzerHashes.Order(StringComparer.Ordinal).ToArray(),
                generatorCallbacks = "NotEstablished",
                generatedOutputManifestSha256 = generatedManifestSha256,
                generatedOutputFiles = generatedFiles.Length,
                generatedOutputBytes = generatedOutputBytes,
                generatedOutputCaptureStatus = generatedCaptureEvidenceStatus,
                generatedOutputCaptureReceipt = generatedCaptureReceiptArtifact is null ? null : new
                {
                    path = generatedCaptureReceiptArtifact, sha256 = generatedCaptureReceiptSha256,
                    qualification = "DiagnosticOnly", admission = "NotAdmitted"
                },
                generatedOutputCaptureAttemptReceipt = generatedCaptureAttemptReceiptArtifact is null ? null : new
                {
                    path = generatedCaptureAttemptReceiptArtifact, sha256 = generatedCaptureAttemptReceiptSha256
                },
                generatedOutputEvidenceRefusal = generatedCaptureRefusal,
                generatorCallbackObservation = "NotEstablished", acceptedZeroOutput = "NotEstablished"
            });
            cscRuntimeLoadJoinSha256 = Convert.ToHexStringLower(SHA256.HashData(cscRuntimeLoadJoinBytes));
            if (runArtifactsDirectory is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-runtime-load-join.json"), cscRuntimeLoadJoinBytes);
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
            compiler = new { path = $"sdk/{sdkVersion}/Roslyn/bincore/csc.exe", version = "5.12.0-1.26569.104" },
            generatedSources = new
            {
                status = generatedCaptureEvidenceStatus, qualification = "DiagnosticOnly", admission = "NotAdmitted",
                captureReceipt = generatedCaptureReceiptArtifact, evidenceRefusal = generatedCaptureRefusal,
                fileCount = generatedFiles.Length, generatedManifestSha256,
                generatorCallbackObservation = "NotEstablished", acceptedZeroOutput = "NotEstablished"
            },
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
        string sdkReferencePack = Path.Combine(stagedSdkRoot, "packs", "Microsoft.NETCore.App.Ref", targetingPackVersion, "ref", "net11.0");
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
        byte[]? cscAnalyzerCrosswalkBytes = null;
        string? cscAnalyzerCrosswalkSha256 = null;
        string? cscAnalyzerCrosswalkStatus = null;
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
            string projectRelativeDirectory = Path.GetRelativePath(sandboxSource, Path.GetDirectoryName(projectPath)!)
                .Replace('\\', '/');
            string projectRelativePrefix = projectRelativeDirectory == "." ? string.Empty : projectRelativeDirectory + "/";
            string[] graphSourcePins = capturedSources.EnumerateArray().Select(source =>
            {
                string path = source.GetProperty("path").GetString() ?? string.Empty;
                string cscPath = path.StartsWith("sdk-generated/", StringComparison.Ordinal)
                    ? projectRelativePrefix + "obj/" + path["sdk-generated/".Length..]
                    : projectRelativePrefix + path;
                string sha256 = source.GetProperty("sha256").GetString() ?? string.Empty;
                int bytes = Convert.FromBase64String(source.GetProperty("base64").GetString() ?? string.Empty).Length;
                return cscPath + ":" + sha256 + ":" + bytes;
            }).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            string[] cscSourcePins = sourceInputRows.Select(source => source.Path + ":" + source.Sha256 + ":" + source.Bytes.Length)
                .Order(StringComparer.OrdinalIgnoreCase).ToArray();
            sdkProjectCscSourceSetMatches = graphSourcePins.SequenceEqual(cscSourcePins, StringComparer.OrdinalIgnoreCase);
            using JsonDocument capturedProjectDocument = JsonDocument.Parse(sdkProjectCaptureBytes);
            JsonElement generatorInputs = capturedProjectDocument.RootElement.GetProperty("snapshot").GetProperty("generatorInputs");
            List<CscAnalyzerImageV1> projectAnalyzerImages = [];
            foreach (string field in new[] { "analyzers", "analyzerDependencies" })
            {
                if (!generatorInputs.TryGetProperty(field, out JsonElement rows) || rows.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (JsonElement row in rows.EnumerateArray())
                    projectAnalyzerImages.Add(new CscAnalyzerImageV1(
                        row.GetProperty("path").GetString() ?? string.Empty,
                        Convert.FromBase64String(row.GetProperty("base64").GetString() ?? string.Empty),
                        row.GetProperty("sha256").GetString() ?? string.Empty));
            }
            CscAnalyzerImageV1[] cscAnalyzerImages = analyzerInputRows.Select(row =>
                new CscAnalyzerImageV1(row.Path, row.Bytes, row.Sha256)).ToArray();
            CscAnalyzerCrosswalkV1 analyzerCrosswalk = CscAnalyzerCrosswalkV1.Create(cscAnalyzerImages, projectAnalyzerImages);
            cscAnalyzerCrosswalkStatus = analyzerCrosswalk.Status;
            cscAnalyzerCrosswalkBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-analyzer-crosswalk-observation/v1",
                status = analyzerCrosswalk.Status,
                accepted = false,
                runId = runArtifactsDirectory is null ? null : Path.GetFileName(runArtifactsDirectory),
                projectSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))),
                sdkProjectCaptureSha256,
                cscInputsManifestSha256,
                cscArgvSha256,
                generatorInputs = analyzerCrosswalk
            });
            cscAnalyzerCrosswalkSha256 = Convert.ToHexStringLower(SHA256.HashData(cscAnalyzerCrosswalkBytes));
            if (runArtifactsDirectory is not null)
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-analyzer-crosswalk-observation.json"), cscAnalyzerCrosswalkBytes);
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
            (string Path, byte[] Bytes, string Sha256)[] sourceRowsForRoslyn = sourceInputRows.Select(row => (row.Path, row.Bytes, row.Sha256)).ToArray();
            (string Path, byte[] Bytes, string Sha256)[] metadataRowsForRoslyn = metadataInputRows.Select(row => (row.Path, row.Bytes, row.Sha256)).ToArray();
            PinnedRoslynCandidateInputs pinnedRoslynInputs = new PinnedRoslynCandidateInputs("Utils.cs", "emu8080.Core",
            sourceRowsForRoslyn, metadataRowsForRoslyn, cscDefines, "Release", "net" + Environment.Version.Major + ".0",
            Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectPath))), "ProjectEvaluated", "SdkDefaults",
            nullableMode: "disable", implicitUsingsMode: "disable",
            languageVersion: "15.0", outputType: "Library");
        (string selector, string[] parameterTypes, string returnType, string bindingId, string moduleName, string semanticId, int resultWidth) =
            targetSelector switch
            {
                "GetLow" => ("emu8080.Core.Utils.GetLow(System.UInt16):System.Byte", new[] { "System.UInt16" }, "System.Byte",
                    "8080-getlow-u16-candidate", "get_low_u16", "candidate.scalar.low-byte", 8),
                "GetValue" => ("emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16", new[] { "System.Byte", "System.Byte" }, "System.UInt16",
                    "8080-getvalue-u8-u8-candidate", "get_value_u8_u8", "candidate.scalar.byte-pair-compose", 16),
                _ => throw new InvalidDataException("CW_8080_TARGET_SELECTOR must be GetLow or GetValue.")
            };
            HwToolchainIdentity roslynToolchain = new HwToolchainIdentity(sdkVersion, "15.0", "hwp-scalar-v1", "circt",
            typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
        HardwareSourceRequest roslynRequest = pinnedRoslynInputs.CreateRequest(roslynToolchain, selector);
        HardwareBindingEntry roslynBinding = new()
        {
            BindingId = bindingId,
            Revision = 1,
            Status = HwBindingStatus.Proposed,
            Source = pinnedRoslynInputs.DescribeSource("C:\\Users\\Yuriy\\Desktop\\8080-emulator-net-master", "NotEstablished",
                "emu8080.Core.Utils", targetSelector, parameterTypes, returnType),
            Hardware = new HardwareBindingHardware
            {
                ModuleName = moduleName, Kind = "combinational", SemanticId = semanticId,
                ResultWidth = resultWidth, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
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
        byte[] capturedGetLowBytes = sourceInputRows.Single(row => row.Path == "Utils.cs").Bytes;
        PrototypeCandidateBindingV2 prototypeBinding = PrototypeCandidateBindingFactoryV2.Create(
            roslynPrototype, sourceTreeSha256,
            Convert.ToHexStringLower(SHA256.HashData(roslynRequestBytes)),
            typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Name + "/" +
                typeof(BoundedRoslynHardwareFrontend).Assembly.GetName().Version,
            capturedGetLowBytes);
        byte[] prototypeBindingBytes = PrototypeCandidateBindingV2Codec.Serialize(prototypeBinding);
        if (PrototypeCandidateBindingV2Codec.Deserialize(prototypeBindingBytes) != prototypeBinding)
            throw new InvalidDataException("Prototype 8080 source/symbol binding did not round-trip canonically.");
        if (prototypeBinding.SourceFileSha256 != sourceInputRows.Single(row => row.Path == "Utils.cs").Sha256 ||
            prototypeBinding.RoslynSymbolSha256 != roslynResult.Admission.Symbol?.SymbolDigest)
            throw new InvalidDataException("Prototype binding did not preserve the exact Csc source-byte pin and Roslyn symbol digest.");
        PrototypeCandidateHandoffV2 prototypeHandoff = PrototypeCandidateHandoffV2Codec.Create(
            validated8080.Validated, prototypeBinding);
        byte[] prototypeHandoffBytes = PrototypeCandidateHandoffV2Codec.Serialize(prototypeHandoff);
            (PrototypeCandidateHandoffV2 Handoff, HwPrototypeValidatedDesign Candidate, PrototypeCandidateBindingV2 Binding) decodedPrototypeHandoff = PrototypeCandidateHandoffV2Codec.Deserialize(prototypeHandoffBytes);
        if (decodedPrototypeHandoff.Handoff != prototypeHandoff ||
            decodedPrototypeHandoff.Candidate.CandidateDesignDigest != prototypeBinding.CandidateDesignDigest ||
            decodedPrototypeHandoff.Binding != prototypeBinding ||
            decodedPrototypeHandoff.Binding.SourceFileSha256 != sourceInputRows.Single(row => row.Path == "Utils.cs").Sha256 ||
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
            candidateStatus = roslynPrototype.Status, generatorObservation = generatedCaptureEvidenceStatus,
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
        Console.WriteLine($"PASS CandidateOnly Roslyn extracted and semantically checked {targetSelector} from captured Csc bytes; canonical HWIR remains NotRun because v0.1 requires a pinned commit.");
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
            cscProcessObservation = cscManagedAssemblyObservationSha256 is null
                ? "NotRun" : "DiagnosticOnlyManagedAssemblyLoadsObserved",
            cscLoadHookSha256, cscLoadChildPid,
            cscManagedAssemblyObservationSha256, cscRuntimeLoadJoinSha256,
            loadedCscAnalyzerImageCount,
            assemblyBytes = File.Exists(builtAssembly) ? new FileInfo(builtAssembly).Length : 0,
            assemblySha256 = File.Exists(builtAssembly) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(builtAssembly))) : null,
            assemblyArtifact = File.Exists(builtAssembly) && runArtifactsDirectory is not null ? "emu8080.Core.dll" : null,
            generatedOutputFiles = generatedFiles.Length,
            generatedOutputBytes = generatedOutputBytes,
            generatedOutputManifestSha256 = generatedManifestSha256,
            generatedOutputCaptureStatus = generatedCaptureEvidenceStatus,
            generatedOutputCaptureReceipt = generatedCaptureReceiptArtifact is null ? null : new
            {
                path = generatedCaptureReceiptArtifact, sha256 = generatedCaptureReceiptSha256,
                qualification = "DiagnosticOnly", admission = "NotAdmitted"
            },
            generatedOutputEvidenceRefusal = generatedCaptureRefusal,
            acceptedZeroOutput = "NotEstablished",
            generatorCallbackObservation = "NotEstablished",
            activeProcessLimit = 4, jobMemoryLimitBytes = 1536L << 20,
            buildPassed
        });
        PersistArtifact("CW_8080_BUILD_RECEIPT_DEST", buildReceipt);
        if (runArtifactsDirectory is not null)
        {
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "8080-build-receipt.json"), buildReceipt);
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "generator-observation.json"), generatorObservationBytes);
            // roslyn-result.json is manifest-pinned and its requestSha256 binds these exact bytes.
            PersistArtifactTo(Path.Combine(runArtifactsDirectory, "roslyn-request.json"), roslynRequestBytes);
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
            requestSha256, sourceTreeSha256, sourcePinDisposition, sourceTreeSha256After, packageInputSha256,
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
                schema = "circuitweave.8080-captured-run/v5",
                runId = Path.GetFileName(runArtifactsDirectory),
                sourcePinDisposition,
                msbuildImportObservation = File.Exists(Path.Combine(runArtifactsDirectory, "8080-msbuild-import-observation.json")) ? new
                {
                    schema = "circuitweave.8080-msbuild-import-observation-manifest-ref/v1",
                    status = "CandidateOnly",
                    scope = "ResolvedEdgesOnly",
                    sdkClosure = "NotEstablished",
                    sdkClosureComplete = false,
                    globalProperties = ManifestArtifactRef(runArtifactsDirectory, "8080-msbuild-root-globals.json"),
                    request = ManifestArtifactRef(runArtifactsDirectory, "8080-msbuild-import-observation-request.json"),
                    response = ManifestArtifactRef(runArtifactsDirectory, "8080-msbuild-import-observation.json"),
                    hostReceipt = ManifestArtifactRef(runArtifactsDirectory, "8080-msbuild-import-observation-host-receipt.json")
                } : null,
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
                cscAnalyzerCrosswalk = cscAnalyzerCrosswalkBytes is null ? null : new
                {
                    path = "csc-analyzer-crosswalk-observation.json",
                    sha256 = cscAnalyzerCrosswalkSha256,
                    bytes = cscAnalyzerCrosswalkBytes.Length,
                    status = cscAnalyzerCrosswalkStatus,
                    accepted = false,
                    dependencyClosure = "NotEvaluated"
                },
                cscLaunchProbeInputs = cscProbeInputsManifestBytes is null ? null : new
                {
                    path = "csc-launch-probe-inputs.json",
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(cscProbeInputsManifestBytes)),
                    bytes = cscProbeInputsManifestBytes.Length
                },
                cscLaunchObservation = cscProbeObservationBytes is null ? null : new
                {
                    path = "csc-launch-observation.json", sha256 = cscProbeObservationSha256,
                    bytes = cscProbeObservationBytes.Length, status = "PinnedLaunchObserved",
                    cscProcessObservation = cscManagedAssemblyObservationSha256 is null
                        ? "NotRun" : "DiagnosticOnlyManagedAssemblyLoadsObserved"
                },
                cscLoadHookInput = cscLoadHookManifestBytes is null ? null : new
                {
                    path = "csc-load-hook-input.json",
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(cscLoadHookManifestBytes)),
                    bytes = cscLoadHookManifestBytes.Length
                },
                cscLoadHookAssembly = cscLoadHookBytes is null ? null : new
                {
                    path = "csc-load-observer/CircuitWeave.CscAssemblyLoadStartupHookV1.dll",
                    sha256 = cscLoadHookSha256, bytes = cscLoadHookBytes.Length
                },
                cscManagedAssemblyLoadObservation = cscManagedAssemblyObservationBytes is null ? null : new
                {
                    path = "csc-managed-assembly-load-observation.json",
                    sha256 = cscManagedAssemblyObservationSha256,
                    bytes = cscManagedAssemblyObservationBytes.Length,
                    processId = cscLoadChildPid
                },
                cscRuntimeLoadJoin = cscRuntimeLoadJoinBytes is null ? null : new
                {
                    path = "csc-runtime-load-join.json", sha256 = cscRuntimeLoadJoinSha256,
                    bytes = cscRuntimeLoadJoinBytes.Length, status = "DiagnosticOnly"
                },
                cscLaunchObservationLog = cscProbeObservationBytes is null ? null : new
                {
                    path = "csc-launch-observation.jsonl",
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(runArtifactsDirectory!, "csc-launch-observation.jsonl")))),
                    bytes = new FileInfo(Path.Combine(runArtifactsDirectory!, "csc-launch-observation.jsonl")).Length
                },
                cscLaunchResponse = cscProbeObservationBytes is null ? null : new
                {
                    path = "csc-launch-response.rsp",
                    sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(runArtifactsDirectory!, "csc-launch-response.rsp")))),
                    bytes = new FileInfo(Path.Combine(runArtifactsDirectory!, "csc-launch-response.rsp")).Length
                },
                generatorObservation = new { path = "generator-observation.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(generatorObservationBytes)) },
                generatedOutputCapture = new
                {
                    status = generatedCaptureEvidenceStatus,
                    qualification = "DiagnosticOnly", admission = "NotAdmitted",
                    receipt = generatedCaptureReceiptArtifact is null ? null : ManifestArtifactRef(runArtifactsDirectory, generatedCaptureReceiptArtifact),
                    attemptedReceipt = generatedCaptureAttemptReceiptArtifact is null ? null : ManifestArtifactRef(runArtifactsDirectory, generatedCaptureAttemptReceiptArtifact),
                    refusal = generatedCaptureRefusal,
                    generatorCallbackObservation = "NotEstablished", acceptedZeroOutput = "NotEstablished"
                },
                buildReceipt = new { path = "8080-build-receipt.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(buildReceipt)) },
                compiledAssembly = File.Exists(Path.Combine(runArtifactsDirectory, "emu8080.Core.dll"))
                    ? ManifestArtifactRef(runArtifactsDirectory, "emu8080.Core.dll") : null,
                roslynResult = new { path = "roslyn-result.json", sha256 = Convert.ToHexStringLower(SHA256.HashData(roslynResultBytes)) },
                candidateHandoff = new
                {
                    path = "candidate-handoff.json", sha256 = prototypeHandoffSha256,
                    bytes = prototypeHandoffBytes.Length, status = "CandidateOnly",
                    canonicalHwirStatus = "NotRun", sourceRevision = "NotEstablished"
                }
            });
            if (captureSameRunTargetInputs)
            {
                if (targetInputExternalReceiptPath is null || sdkProjectCaptureBytes is null ||
                    cscManagedAssemblyObservationBytes is null || cscRuntimeLoadJoinBytes is null || cscLoadChildPid is null ||
                    runArtifactsDirectory is null)
                    throw new InvalidDataException("Same-run target-input manifest requires a captured receipt, SDK project snapshot and managed Csc observation.");
                cscRuntimeImageBundle = CscRuntimeImageBundleWriterV1.Capture(root, runArtifactsDirectory,
                    Path.GetFileName(runArtifactsDirectory), cscManagedAssemblyObservationBytes);
                targetInputCapturedImages = CscTargetInputBundleV1.Load(targetInputExternalReceiptPath, out targetInputSidecarBytes);
                if (targetInputSidecarBytes.Length is < 2 or > CSharpHlsSameRunTargetInputsV1Reader.MaximumArtifactBytes)
                    throw new InvalidDataException("Same-run target-input receipt exceeds the Core reader byte limit.");
                targetInputSidecarSha256 = Convert.ToHexStringLower(SHA256.HashData(targetInputSidecarBytes));
                PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-target-input-capture.json"), targetInputSidecarBytes);
                JsonObject v7 = JsonNode.Parse(runManifest)?.AsObject()
                    ?? throw new InvalidDataException("Could not construct the finalized v7 run manifest.");
                v7["schema"] = CSharpHlsCapturedRunV7RuntimeImageBundleReader.RunManifestSchema;
                v7["cscInputs"]!["bytes"] = cscInputsManifestBytes.Length;
                v7["cscTargetInputCapture"] = new JsonObject
                {
                    ["path"] = "csc-target-input-capture.json",
                    ["bytes"] = targetInputSidecarBytes.Length,
                    ["sha256"] = targetInputSidecarSha256
                };
                v7["cscRuntimeImageBundle"] = new JsonObject
                {
                    ["path"] = "csc-runtime-image-bundle/manifest.json",
                    ["bytes"] = cscRuntimeImageBundle.ManifestBytes.Length,
                    ["sha256"] = cscRuntimeImageBundle.ManifestSha256
                };
                runManifest = JsonSerializer.SerializeToUtf8Bytes(v7);
                    CSharpHlsSameRunTargetInputsPinsV1 targetPins = new CSharpHlsSameRunTargetInputsPinsV1(Path.GetFileName(runArtifactsDirectory),
                    Convert.ToHexStringLower(SHA256.HashData(runManifest)), runManifest.Length,
                    sdkProjectCaptureSha256!, sdkProjectCaptureBytes.Length,
                    Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(projectAssets))), checked((int)new FileInfo(projectAssets).Length),
                    cscInputsManifestSha256, cscInputsManifestBytes.Length,
                    targetInputSidecarSha256, targetInputSidecarBytes.Length);
                bool accepted = targetInputCaptureVersion == "2"
                    ? CSharpHlsSameRunTargetInputsV1Reader.TryReadV3(runManifest, sdkProjectCaptureBytes,
                        File.ReadAllBytes(projectAssets), cscInputsManifestBytes, targetInputSidecarBytes,
                        cscRuntimeImageBundle.ManifestBytes, cscManagedAssemblyObservationBytes, cscRuntimeLoadJoinBytes,
                        targetInputCapturedImages, cscRuntimeImageBundle.Images, targetPins,
                        out CSharpHlsSameRunTargetInputsResultV1? sameRunTargetResult, out string targetInputRefusal)
                    : CSharpHlsSameRunTargetInputsV1Reader.TryReadV2(runManifest, sdkProjectCaptureBytes,
                        File.ReadAllBytes(projectAssets), cscInputsManifestBytes, targetInputSidecarBytes,
                        cscRuntimeImageBundle.ManifestBytes, cscManagedAssemblyObservationBytes, cscRuntimeLoadJoinBytes,
                        targetInputCapturedImages, cscRuntimeImageBundle.Images, targetPins,
                        out sameRunTargetResult, out targetInputRefusal);
                if (!accepted)
                    throw new InvalidDataException("Core same-run target-input reader refused the finalized v7 bundle: " + targetInputRefusal);
                Console.WriteLine((targetInputCaptureVersion == "2" ? "SAME_RUN_TARGET_INPUTS_V3 " : "SAME_RUN_TARGET_INPUTS_V2 ") + JsonSerializer.Serialize(sameRunTargetResult));
                foreach ((string capturedPath, ReadOnlyMemory<byte> capturedBytes) in targetInputCapturedImages)
                {
                    string bundlePath = capturedPath.Replace('/', Path.DirectorySeparatorChar);
                    PersistArtifactTo(Path.Combine(runArtifactsDirectory, "csc-target-input-images", bundlePath), capturedBytes.ToArray());
                }
            }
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
    WindowsAppContainerProcessHostV1.Request cscRequest = new WindowsAppContainerProcessHostV1.Request(lease,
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
    WindowsAppContainerProcessHostV1.Request exactCscRequest = new WindowsAppContainerProcessHostV1.Request(lease,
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
    WindowsAppContainerProcessHostV1.Request aliasPolicyRequest = Request(lease, "appcontainer-alias-probe", assembly,
        aliasPolicyResult, outside, port, tools, app, output, temp, localAppData, userProfile) with
    {
        WorkingDirectory = aliasPolicyPath,
        ExternalWorkingDirectoryAlias = new(aliasPolicyPath, "app/cwd-alias-project"),
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    };
    (string ReadGrantSetSha256, string WriteGrantSetSha256) aliasGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(aliasPolicyRequest);
    (string ReadGrantSetSha256, string WriteGrantSetSha256) noAliasGrantDigests = WindowsAppContainerProcessHostV1.ComputeGrantSetSha256(
        aliasPolicyRequest with { ExternalWorkingDirectoryAlias = null });
    if (aliasGrantDigests.ReadGrantSetSha256 == noAliasGrantDigests.ReadGrantSetSha256 ||
        aliasGrantDigests.WriteGrantSetSha256 != noAliasGrantDigests.WriteGrantSetSha256)
        throw new InvalidOperationException("External alias path/parent traversal must affect only the host-declared read grant-set digest.");
    WindowsAppContainerProcessHostV1.Result aliasPolicyRun;
    try { aliasPolicyRun = WindowsAppContainerProcessHostV1.Run(aliasPolicyRequest); }
    finally { CleanupExternalAliasParent(aliasPolicyPath, aliasTarget); }
    if (GetDirectoryAclSddl(Path.GetTempPath()) != tempRootAclBeforeAliases)
        throw new InvalidOperationException("External alias policy changed the global TEMP DACL.");
    if (aliasPolicyRun.Status != "CandidateOnly" || !aliasPolicyRun.IsSuccessfulIsolatedCandidate() ||
        aliasPolicyRun.ReadGrantSetSha256 != aliasGrantDigests.ReadGrantSetSha256 ||
        aliasPolicyRun.WriteGrantSetSha256 != aliasGrantDigests.WriteGrantSetSha256 ||
        aliasPolicyRun.ExitCode != 0 || aliasPolicyRun.TimedOut ||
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
    WindowsAppContainerProcessHostV1.Result timeout = WindowsAppContainerProcessHostV1.Run(Request(lease, "appcontainer-sleep-probe", assembly,
        sleepMarker, outside, port, tools, app, output, temp, localAppData, userProfile) with
    {
        TimeoutSeconds = 2,
        DirectoryJunctions = [new("app/authorized-output-junction", "output")]
    });
    if (!timeout.TimedOut || timeout.Cancelled || timeout.Status != "Refused" || timeout.IsSuccessfulIsolatedCandidate() ||
        !timeout.ProcessCreated || !timeout.ProcessAssignedToJob || !timeout.ProcessResumed || timeout.AppliedTimeoutMilliseconds != 2000 ||
        !timeout.JobClosed ||
        !timeout.AppContainerProfileDeleted || !timeout.AclsRestored)
        throw new InvalidOperationException("AppContainer timeout or cleanup failed: " + string.Join(" | ", timeout.Diagnostics));
    Console.WriteLine("PASS AppContainer timeout terminates the job and restores profile/ACLs.");

    using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
    WindowsAppContainerProcessHostV1.Result cancelled = WindowsAppContainerProcessHostV1.Run(Request(lease, "appcontainer-sleep-probe", assembly,
        Path.Combine(output, "cancel-probe.json"), outside, port, tools, app, output, temp, localAppData, userProfile)
        with
        {
            CancellationToken = cancellation.Token,
            DirectoryJunctions = [new("app/authorized-output-junction", "output")]
        });
    if (cancelled.TimedOut || !cancelled.Cancelled || cancelled.Status != "Refused" ||
        cancelled.IsSuccessfulIsolatedCandidate() || !cancelled.ProcessCreated || !cancelled.ProcessAssignedToJob ||
        !cancelled.ProcessResumed || cancelled.AppliedTimeoutMilliseconds is null || cancelled.JobClosed != true ||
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
    FileSystemAccessRule[] actual = rules.Cast<FileSystemAccessRule>().ToArray();
    return security.AreAccessRulesProtected && security.GetOwner(typeof(SecurityIdentifier)).Equals(expectedOwner) &&
        actual.Length == 2 && actual.All(rule => rule.AccessControlType == AccessControlType.Allow &&
            rule.FileSystemRights == FileSystemRights.FullControl &&
            rule.InheritanceFlags == (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit) &&
            rule.PropagationFlags == PropagationFlags.None) &&
        actual.Any(rule => rule.IdentityReference.Equals(expectedOwner)) &&
        actual.Any(rule => rule.IdentityReference.Equals(system));
}

static bool IsSameProcessRunning(WindowsAppContainerProcessHostV1.SuspendedChildIdentity? identity)
{
    if (identity is null) return false;
    try
    {
        using Process process = Process.GetProcessById(checked((int)identity.ProcessId));
        return !process.HasExited && process.StartTime.ToUniversalTime().ToFileTimeUtc() == identity.CreationTimeFileTimeUtc;
    }
    catch (ArgumentException) { return false; }
    catch (InvalidOperationException) { return false; }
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
        WindowsAppContainerProcessHostV1.Request request = new WindowsAppContainerProcessHostV1.Request(lease,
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
    if (mode == "appcontainer-identity-probe")
    {
        if (probeArgs.Length != 1) return 64;
        File.WriteAllText(probeArgs[0], JsonSerializer.Serialize(new { processId = Environment.ProcessId }));
        return 0;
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
    using TcpClient client = new TcpClient();
    using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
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

static void EnsureNoReparsePath(string path)
{
    string fullPath = Path.GetFullPath(path);
    string root = Path.GetPathRoot(fullPath) ?? throw new InvalidDataException("Path has no root.");
    string current = root;
    foreach (string segment in fullPath[root.Length..].Split(Path.DirectorySeparatorChar,
                 StringSplitOptions.RemoveEmptyEntries))
    {
        current = Path.Combine(current, segment);
        if (!File.Exists(current) && !Directory.Exists(current))
            throw new FileNotFoundException("Expected probe input path does not exist.", current);
        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Csc probe input path contains a reparse point: " + current);
    }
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

static string FindPinnedSdkRepositoryRoot(string startDirectory)
{
    DirectoryInfo? directory = new(Path.GetFullPath(startDirectory));
    while (directory is not null)
    {
        string globalJson = Path.Combine(directory.FullName, "global.json");
        if (File.Exists(globalJson))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(globalJson));
            if (document.RootElement.TryGetProperty("sdk", out JsonElement sdk) &&
                sdk.ValueKind == JsonValueKind.Object && sdk.TryGetProperty("version", out JsonElement version) &&
                version.ValueKind == JsonValueKind.String && Version.TryParse(version.GetString(), out _))
                return Path.TrimEndingDirectorySeparator(directory.FullName);
            throw new InvalidDataException("Nearest global.json does not contain a valid SDK version: " + globalJson);
        }
        directory = directory.Parent;
    }
    throw new DirectoryNotFoundException("No source-pinned global.json was found above the host assembly directory: " + startDirectory);
}

static string ResolveDotnetSdkVersion(string host, string workingDirectory)
{
    using Process process = new Process
    {
        StartInfo = new ProcessStartInfo(host, "--version")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        }
    };
    if (!process.Start()) throw new InvalidOperationException("Could not start dotnet --version in " + workingDirectory);
    string stdout = process.StandardOutput.ReadToEnd().Trim();
    string stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0 || !Version.TryParse(stdout, out _))
        throw new InvalidOperationException("Could not resolve dotnet SDK in " + workingDirectory + ": " + stderr);
    return stdout;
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

static object CopyPinnedPackage(string fileName, string expectedSha256, string destinationDirectory)
{
    string packageDirectory = Environment.GetEnvironmentVariable("CW_8080_APPREF_PACKAGE_DIR")
        ?? throw new InvalidOperationException("CW_8080_APPREF_PACKAGE_DIR is required for pinned offline reference-pack packages.");
    string source = Path.GetFullPath(Path.Combine(packageDirectory, fileName));
    EnsureNoReparsePath(source);
    byte[] bytes = File.ReadAllBytes(source);
    string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
    if (sha256 != expectedSha256)
        throw new InvalidDataException("Offline reference-pack package bytes differ from the source pin: " + fileName);
    string destination = Path.Combine(destinationDirectory, fileName);
    if (File.Exists(destination))
    {
        byte[] existing = File.ReadAllBytes(destination);
        if (!existing.AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Offline reference-pack feed destination already contains different bytes: " + fileName);
    }
    else File.WriteAllBytes(destination, bytes);
    return new { path = fileName, bytes = bytes.Length, sha256 };
}

static object ManifestArtifactRef(string runDirectory, string fileName)
{
    string path = Path.Combine(runDirectory, fileName);
    byte[] bytes = File.ReadAllBytes(path);
    return new { path = fileName, bytes = bytes.LongLength, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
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
    ProcessStartInfo start = new ProcessStartInfo("cmd.exe")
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

static class GeneratedOutputCaptureReceiptFixtures
{
    private sealed record Pin(string Path, long Bytes, string Sha256, string CapturedPath);

    internal static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-generated-output-capture-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string generatedRoot = Path.Combine(root, "generatedfilesout");
            string captureBase = Path.Combine(root, "capture");
            string executable = Path.Combine(root, "csc.exe");
            string executableSha = new('a', 64);
            string responseSha = new('b', 64);
            string[] arguments = ["/noconfig", "@csc.rsp"];
            const int probePid = 101;
            const int childPid = 102;

            string nonemptyCapture = Path.Combine(captureBase, "capture-nonempty");
            Directory.CreateDirectory(nonemptyCapture);
            byte[] generatedBytes = "class Generated {}"u8.ToArray();
            string generatedPath = Path.Combine(nonemptyCapture, "Generated.cs");
            File.WriteAllBytes(generatedPath, generatedBytes);
            byte[] nonempty = Receipt(probePid, childPid, 0, executable, executableSha, arguments,
                responseSha, generatedRoot, nonemptyCapture,
                [new Pin("Generated.cs", generatedBytes.Length, Hash(generatedBytes), generatedPath)]);
            Validate(nonempty, "Captured", probePid, childPid, 0, executable, executableSha,
                arguments, responseSha, generatedRoot, captureBase);
            string receiptPath = Path.Combine(root, "receipt.json");
            File.WriteAllBytes(receiptPath, nonempty);
            string probeJsonlPath = Path.Combine(root, "probe.jsonl");
            var launchRecord = new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "launch", probePid,
                targetExecutablePath = executable, targetExecutableSha256 = executableSha,
                targetPathPinMatched = true, targetHashPinMatched = true, arguments
            };
            var responseRecord = new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "response-snapshot",
                sourceHeldReadOnlyUntilChildExit = true, responseSha256 = responseSha
            };
            var resultRecord = new
            {
                schema = "hybridcpu.csc-launch-probe/v1", record = "result",
                status = "Exited", generatedOutputCaptureStatus = "Captured", generatedOutputReceipt = receiptPath,
                childStarted = true, childPid, childExitCode = 0
            };
            File.WriteAllLines(probeJsonlPath,
            [
                JsonSerializer.Serialize(launchRecord), JsonSerializer.Serialize(responseRecord),
                JsonSerializer.Serialize(resultRecord)
            ], new UTF8Encoding(false));
            JoinProbeJsonl(receiptPath, probeJsonlPath, executable, executableSha, generatedRoot, captureBase);
            ProcessStartInfo cli = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true
            };
            cli.ArgumentList.Add(typeof(GeneratedOutputCaptureReceiptFixtures).Assembly.Location);
            foreach (string argument in new[]
                     {
                         "generated-output-capture-join-fixture", receiptPath, probeJsonlPath,
                         executable, executableSha, generatedRoot, captureBase
                     })
                cli.ArgumentList.Add(argument);
            using (Process child = Process.Start(cli) ?? throw new InvalidOperationException("Could not start generated-output join fixture CLI."))
            {
                string stdout = child.StandardOutput.ReadToEnd();
                string stderr = child.StandardError.ReadToEnd();
                child.WaitForExit();
                if (child.ExitCode != 0 || !stdout.Contains("PASS HB CscLaunchProbe JSONL", StringComparison.Ordinal))
                    throw new InvalidOperationException("Generated-output join fixture CLI failed: " + stdout + stderr);
            }
            ExpectProbeJsonlRefusal(probeJsonlPath, receiptPath, executable, executableSha, generatedRoot, captureBase,
                launchRecord with { targetPathPinMatched = false }, "launch path-pin mismatch");
            ExpectProbeJsonlRefusal(probeJsonlPath, receiptPath, executable, executableSha, generatedRoot, captureBase,
                launchRecord with { targetHashPinMatched = false }, "launch hash-pin mismatch");
            ExpectProbeJsonlRefusal(probeJsonlPath, receiptPath, executable, executableSha, generatedRoot, captureBase,
                resultRecord with { status = "ProbeFailure" }, "non-Exited result");

            string emptyCapture = Path.Combine(captureBase, "capture-empty");
            Directory.CreateDirectory(emptyCapture);
            byte[] empty = Receipt(probePid, childPid, 0, executable, executableSha, arguments,
                responseSha, generatedRoot, emptyCapture, []);
            Validate(empty, "Captured", probePid, childPid, 0, executable, executableSha,
                arguments, responseSha, generatedRoot, captureBase);

            ExpectRefusal(() => Validate(null, "OutputDirectoryMissing", probePid, childPid, 0,
                executable, executableSha, arguments, responseSha, generatedRoot, captureBase), "missing receipt");
            ExpectRefusal(() => Validate(nonempty, "Refused", probePid, childPid, 0,
                executable, executableSha, arguments, responseSha, generatedRoot, captureBase), "refused result");
            File.WriteAllBytes(generatedPath, "class Mutated {}"u8.ToArray());
            ExpectRefusal(() => Validate(nonempty, "Captured", probePid, childPid, 0,
                executable, executableSha, arguments, responseSha, generatedRoot, captureBase), "mutated staged bytes");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    internal static void Validate(byte[]? receiptBytes, string resultStatus, int expectedProbePid,
        int expectedChildPid, int expectedChildExitCode, string expectedExecutablePath,
        string expectedExecutableSha256, string[] expectedArguments, string expectedResponseSha256,
        string expectedGeneratedRoot, string expectedCaptureBase)
    {
        if (resultStatus != "Captured" || receiptBytes is null || receiptBytes.Length is < 2 or > 4 * 1024 * 1024)
            throw new InvalidDataException("Generated-output receipt is missing, refused or oversized.");
        using JsonDocument document = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement receipt = document.RootElement;
        string captureDirectory = Path.GetFullPath(receipt.GetProperty("captureDirectory").GetString() ?? string.Empty);
        string captureBase = Path.GetFullPath(expectedCaptureBase) + Path.DirectorySeparatorChar;
        string executablePath = Path.GetFullPath(receipt.GetProperty("executablePath").GetString() ?? string.Empty);
        string generatedRoot = Path.GetFullPath(receipt.GetProperty("generatedFilesOutRoot").GetString() ?? string.Empty);
        string[] arguments = receipt.GetProperty("arguments").EnumerateArray()
            .Select(item => item.GetString() ?? string.Empty).ToArray();
        if (receipt.GetProperty("schema").GetString() != "hybridcpu.csc-generated-output-capture/v1" ||
            receipt.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
            receipt.GetProperty("admission").GetString() != "NotAdmitted" ||
            receipt.GetProperty("probePid").GetInt32() != expectedProbePid ||
            receipt.GetProperty("childPid").GetInt32() != expectedChildPid ||
            receipt.GetProperty("childExitCode").GetInt32() != expectedChildExitCode || expectedChildExitCode != 0 ||
            !executablePath.Equals(Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase) ||
            receipt.GetProperty("executableSha256").GetString() != expectedExecutableSha256 ||
            !arguments.SequenceEqual(expectedArguments, StringComparer.Ordinal) ||
            receipt.GetProperty("argvSha256").GetString() != Hash(JsonSerializer.SerializeToUtf8Bytes(arguments)) ||
            receipt.GetProperty("responseSha256").GetString() != expectedResponseSha256 ||
            !generatedRoot.Equals(Path.GetFullPath(expectedGeneratedRoot), StringComparison.OrdinalIgnoreCase) ||
            !captureDirectory.StartsWith(captureBase, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(captureDirectory))
            throw new InvalidDataException("Generated-output receipt does not join the exact pinned Csc launch and response.");

        JsonElement[] rows = receipt.GetProperty("files").EnumerateArray().ToArray();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (JsonElement row in rows)
        {
            string relative = row.GetProperty("path").GetString() ?? string.Empty;
            if (Path.IsPathRooted(relative) || relative.Split(['/', '\\']).Any(part => part is "" or "." or "..") || !seen.Add(relative))
                throw new InvalidDataException("Generated-output receipt contains an unsafe or duplicate file path.");
            string path = Path.GetFullPath(row.GetProperty("capturedPath").GetString() ?? string.Empty);
            string expectedPath = Path.GetFullPath(Path.Combine(captureDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.Equals(expectedPath, StringComparison.OrdinalIgnoreCase) || !IsUnder(path, captureDirectory) || !File.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Generated-output receipt captured path is unsafe or absent.");
            byte[] bytes = File.ReadAllBytes(path);
            long expectedBytes = row.GetProperty("bytes").GetInt64();
            string expectedSha = row.GetProperty("sha256").GetString() ?? string.Empty;
            totalBytes = checked(totalBytes + bytes.LongLength);
            if (bytes.LongLength != expectedBytes || expectedBytes is < 0 or > 16 * 1024 * 1024 ||
                totalBytes > 64 * 1024 * 1024 || Hash(bytes) != expectedSha)
                throw new InvalidDataException("Generated-output staged bytes differ from receipt pins or exceed limits.");
        }
        if (Directory.GetFiles(captureDirectory, "*", SearchOption.AllDirectories).Length != rows.Length)
            throw new InvalidDataException("Generated-output staged inventory has unreceipted or missing files.");
    }

    internal static void JoinProbeJsonl(string receiptPath, string probeJsonlPath,
        string expectedExecutablePath, string expectedExecutableSha256, string expectedGeneratedRoot,
        string expectedCaptureBase)
    {
        JsonElement[] records = File.ReadLines(probeJsonlPath).Select(line =>
        {
            using JsonDocument document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 12 });
            return document.RootElement.Clone();
        }).ToArray();
        if (records.Length != 3 || records[0].GetProperty("record").GetString() != "launch" ||
            records[1].GetProperty("record").GetString() != "response-snapshot" ||
            records[2].GetProperty("record").GetString() != "result" ||
            records.Any(record => record.GetProperty("schema").GetString() != "hybridcpu.csc-launch-probe/v1"))
            throw new InvalidDataException("HB probe JSONL must contain exactly one ordered launch, response-snapshot and result record.");
        JsonElement launch = records[0];
        JsonElement response = records[1];
        JsonElement result = records[2];
        if (!launch.GetProperty("targetPathPinMatched").GetBoolean() ||
            !launch.GetProperty("targetHashPinMatched").GetBoolean() ||
            result.GetProperty("status").GetString() != "Exited" ||
            !response.GetProperty("sourceHeldReadOnlyUntilChildExit").GetBoolean() ||
            !result.GetProperty("childStarted").GetBoolean() ||
            !Path.GetFullPath(launch.GetProperty("targetExecutablePath").GetString() ?? string.Empty)
                .Equals(Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase) ||
            launch.GetProperty("targetExecutableSha256").GetString() != expectedExecutableSha256 ||
            !Path.GetFullPath(result.GetProperty("generatedOutputReceipt").GetString() ?? string.Empty)
                .Equals(Path.GetFullPath(receiptPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("HB probe JSONL does not match the caller-supplied receipt and Csc pins.");
        string[] observedArguments = launch.GetProperty("arguments").EnumerateArray()
            .Select(argument => argument.GetString() ?? string.Empty).ToArray();
        Validate(File.ReadAllBytes(receiptPath), result.GetProperty("generatedOutputCaptureStatus").GetString() ?? string.Empty,
            launch.GetProperty("probePid").GetInt32(), result.GetProperty("childPid").GetInt32(),
            result.GetProperty("childExitCode").GetInt32(), expectedExecutablePath, expectedExecutableSha256,
            observedArguments, response.GetProperty("responseSha256").GetString() ?? string.Empty,
            expectedGeneratedRoot, expectedCaptureBase);
    }

    private static void ExpectProbeJsonlRefusal(string probeJsonlPath, string receiptPath,
        string executable, string executableSha, string generatedRoot, string captureBase,
        object changedRecord, string vector)
    {
        string original = File.ReadAllText(probeJsonlPath);
        try
        {
            JsonElement[] records = original.Split([Environment.NewLine], StringSplitOptions.RemoveEmptyEntries)
                .Select(line =>
                {
                    using JsonDocument document = JsonDocument.Parse(line);
                    return document.RootElement.Clone();
                }).ToArray();
            string changedJson = JsonSerializer.Serialize(changedRecord);
            string changedType = changedRecord.GetType().GetProperty("record")!.GetValue(changedRecord)!.ToString()!;
            int index = changedType switch { "launch" => 0, "result" => 2, _ => throw new InvalidOperationException("Unsupported mutation record.") };
            string[] lines = records.Select(record => JsonSerializer.Serialize(record)).ToArray();
            lines[index] = changedJson;
            File.WriteAllLines(probeJsonlPath, lines, new UTF8Encoding(false));
            try
            {
                JoinProbeJsonl(receiptPath, probeJsonlPath, executable, executableSha, generatedRoot, captureBase);
            }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("HB probe JSONL fixture did not refuse " + vector + ".");
        }
        finally
        {
            File.WriteAllText(probeJsonlPath, original, new UTF8Encoding(false));
        }
    }

    private static byte[] Receipt(int probePid, int childPid, int exitCode, string executablePath,
        string executableSha256, string[] arguments, string responseSha256, string generatedRoot,
        string captureDirectory, Pin[] files) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "hybridcpu.csc-generated-output-capture/v1",
        qualification = "DiagnosticOnly", admission = "NotAdmitted", probePid, childPid,
        childExitCode = exitCode, executablePath, executableSha256, arguments,
        argvSha256 = Hash(JsonSerializer.SerializeToUtf8Bytes(arguments)), responseSha256,
        generatedFilesOutRoot = Path.GetFullPath(generatedRoot), captureDirectory = Path.GetFullPath(captureDirectory),
        files = files.Select(file => new { path = file.Path, bytes = file.Bytes, sha256 = file.Sha256, capturedPath = file.CapturedPath })
    });

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static bool IsUnder(string path, string directory) =>
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static void ExpectRefusal(Action action, string vector)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Generated-output receipt fixture did not refuse " + vector + ".");
    }
}
