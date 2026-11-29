using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CircuitWeave.RoslynSandbox;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.RoslynSandbox.Linux;

/// <summary>Host-local, externally reviewed paths and exact component pins.</summary>
public sealed record LinuxRoslynSandboxHostOptions(
    string RuntimeRoot,
    string DriverRoot,
    string DriverAssemblyName,
    string BubblewrapPath,
    string DelegatedCgroupRoot,
    string PrivateStagingRoot,
    RoslynSandboxPin ExpectedRoslyn,
    RoslynSandboxPin ExpectedRuntime,
    RoslynSandboxPin ExpectedDriver,
    string? HostBudgetAttestationPath = null,
    string? HostBudgetAttestationSha256 = null);

/// <summary>
/// Linux-only fixed-purpose Roslyn GeneratorDriver host. It refuses absent delegated cgroup-v2
/// controllers and never accepts a caller-supplied command, executable, working directory, or
/// output path. Its result/receipt remains untrusted until an independent authority authenticates it.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxRoslynGeneratorSandboxHost : IRoslynGeneratorSandboxHost
{
    private const string AttachMarker = "CW-ROS-SUPERVISOR-ATTACHED\n";
    private const long PrivateTmpBytes = 64L * 1024 * 1024;
    private const string WorkerAssemblyName = "CircuitWeave.RoslynSandbox.Linux.dll";
    private readonly LinuxRoslynSandboxHostOptions _options;

    /// <summary>Maps the pinned compiler profile's explicit optimization mode to Roslyn.</summary>
    public static OptimizationLevel ParseOptimizationLevel(string? value) => value switch
    {
        "debug" => OptimizationLevel.Debug,
        "release" => OptimizationLevel.Release,
        _ => throw new InvalidDataException("Unsupported generator optimization level.")
    };

    /// <summary>Creates a host bound to reviewed runtime, driver, cgroup, and staging roots.</summary>
    public LinuxRoslynGeneratorSandboxHost(LinuxRoslynSandboxHostOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("CW-ROS-SANDBOX-OS: Linux sandbox host only.");
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("CW-ROS-SANDBOX-ARCH: only reviewed Linux x64 mounts are supported.");
        ValidateConfiguredRoots(options);
    }

    /// <summary>Hashes the exact configured components for operator pin review.</summary>
    public static (string Roslyn, string Runtime, string Driver) ComputeConfiguredPins(
        LinuxRoslynSandboxHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (HashRoslynAssemblies(options.DriverRoot), HashTree(options.RuntimeRoot),
            HashDriver(options.DriverRoot, options.BubblewrapPath));
    }

    /// <summary>Executes the fixed Roslyn worker over immutable, pinned request bytes.</summary>
    public async Task<RoslynGeneratorSandboxResult> ExecuteAsync(
        RoslynGeneratorSandboxRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        RequireRequestPins(request);
        string runtimePin = HashTree(_options.RuntimeRoot);
        string roslynPin = HashRoslynAssemblies(_options.DriverRoot);
        string driverPin = HashDriver(_options.DriverRoot, _options.BubblewrapPath);
        if (!PinMatches(runtimePin, _options.ExpectedRuntime) || !PinMatches(runtimePin, request.Runtime) ||
            !PinMatches(roslynPin, _options.ExpectedRoslyn) || !PinMatches(roslynPin, request.Roslyn) ||
            !PinMatches(driverPin, _options.ExpectedDriver) || !PinMatches(driverPin, request.Driver))
            throw Refuse("CW-ROS-SANDBOX-PIN", "Configured component bytes differ from the pinned request.");

        CgroupV2HierarchyPathResolution hierarchy = ValidateCgroupParent(_options.DelegatedCgroupRoot);
        (CgroupV2HostBudgetAttestation hostBudget, string hostBudgetSha256) =
            CgroupV2HostBudgetAttestationLoader.LoadPinned(
                _options.HostBudgetAttestationPath ?? string.Empty,
                _options.HostBudgetAttestationSha256 ?? string.Empty,
                hierarchy, _options.DelegatedCgroupRoot, Environment.MachineName,
                CgroupV2HostBudgetAttestationLoader.ReadCgroupNamespace(), DateTimeOffset.UtcNow,
                TimeSpan.FromMilliseconds(request.Limits.MaxWallTimeMilliseconds + 10_000L));
        string cgroupPath = Path.Combine(_options.DelegatedCgroupRoot, "cw-roslyn-" + Guid.NewGuid().ToString("N"));
        string stagePath = Path.Combine(_options.PrivateStagingRoot, "cw-roslyn-" + Guid.NewGuid().ToString("N"));
        bool cgroupCreated = false;
        Process? supervisor = null;
        BoundedCapture? capture = null;
        try
        {
            Directory.CreateDirectory(cgroupPath);
            cgroupCreated = true;
            Directory.CreateDirectory(stagePath);
            SetDirectoryMode(stagePath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            PrepareCgroup(cgroupPath, request.Limits);
            CgroupBudgetSnapshot budgetBefore = ReadCgroupBudgetSnapshot(
                cgroupPath, hierarchy.Mount!.MountPoint, hostBudget, hostBudgetSha256);
            (string inputRoot, SandboxWireManifest manifest) = StageInputs(stagePath, request);
            capture = new BoundedCapture(request.Limits.MaxOutputBytes);
            int outputOverflow = 0;
            supervisor = StartSupervisor(cgroupPath, inputRoot, request, capture,
                _options.BubblewrapPath, _options.RuntimeRoot, _options.DriverRoot,
                () => { Interlocked.Exchange(ref outputOverflow, 1); try { KillCgroup(cgroupPath); } catch { } });
            Stopwatch elapsed = Stopwatch.StartNew();
            Task exitTask = supervisor.WaitForExitAsync();
            Task timeoutTask = Task.Delay(request.Limits.MaxWallTimeMilliseconds, CancellationToken.None);
            Task cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            Task completed = await Task.WhenAny(exitTask, timeoutTask, cancellationTask).ConfigureAwait(false);
            bool timedOut = completed != exitTask && !cancellationToken.IsCancellationRequested;
            bool cancelled = cancellationToken.IsCancellationRequested;
            elapsed.Stop();
            if (timedOut || cancelled || Volatile.Read(ref outputOverflow) != 0)
            {
                KillCgroup(cgroupPath);
                TryKillProcessTree(supervisor);
            }
            try { await supervisor.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                KillCgroup(cgroupPath);
                TryKillProcessTree(supervisor);
                try { await supervisor.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
                catch (TimeoutException) { }
            }
            await capture.Completion.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            elapsed.Stop();

            // Kill any detached descendant after the fixed worker exits. The cgroup event must
            // show the entire group empty before output or completion is considered.
            KillCgroup(cgroupPath);
            bool descendantsReaped = await WaitForCgroupEmptyAsync(cgroupPath, TimeSpan.FromSeconds(5))
                .ConfigureAwait(false);
            CgroupActual actual = ReadActualCgroup(cgroupPath);
            CgroupBudgetSnapshot budgetAfter = ReadCgroupBudgetSnapshot(
                cgroupPath, hierarchy.Mount!.MountPoint, hostBudget, hostBudgetSha256);
            var revalidatedAttestation = CgroupV2HostBudgetAttestationLoader.LoadPinned(
                _options.HostBudgetAttestationPath ?? string.Empty,
                _options.HostBudgetAttestationSha256 ?? string.Empty,
                hierarchy, _options.DelegatedCgroupRoot, Environment.MachineName,
                CgroupV2HostBudgetAttestationLoader.ReadCgroupNamespace(), DateTimeOffset.UtcNow,
                TimeSpan.Zero);
            bool budgetStable = budgetBefore.Effective.HierarchySha256 == budgetAfter.Effective.HierarchySha256 &&
                revalidatedAttestation.Sha256 == hostBudgetSha256 &&
                budgetBefore.OomKillEvents == budgetAfter.OomKillEvents &&
                budgetAfter.MemoryCurrentBytes <= budgetAfter.Effective.MemoryMaxBytes;
            bool attached = capture.StandardOutput.StartsWith(AttachMarker, StringComparison.Ordinal);
            int exitCode = supervisor.HasExited ? supervisor.ExitCode : -1;
            byte[] stdout = capture.StandardOutputBytes;
            byte[] stderr = capture.StandardErrorBytes;
            string stdoutSha = Sha(stdout);
            string stderrSha = Sha(stderr);
            string? workerDiagnostic = ExtractWorkerDiagnostic(stderr);
            int? sandboxChildExitCode = ExtractSandboxChildExitCode(stdout);
            SandboxWireOutput? wireOutput = null;
            ImmutableArray<RoslynGeneratedSource> generated = [];
            bool outputVerified = Volatile.Read(ref outputOverflow) == 0 && TryReadWorkerOutput(stdout, request, out wireOutput, out generated);
            bool completedSuccessfully = attached && Volatile.Read(ref outputOverflow) == 0 && !timedOut && !cancelled &&
                exitCode == 0 && descendantsReaped && outputVerified && budgetStable;
            RoslynSandboxIsolationReceipt receipt = CreateReceipt(request, actual, budgetBefore, budgetAfter,
                hostBudgetSha256, budgetStable, elapsed.ElapsedMilliseconds, stdout.Length + (long)stderr.Length,
                attached, descendantsReaped, outputVerified, completedSuccessfully);
            return new RoslynGeneratorSandboxResult(request.RequestDigest, exitCode, timedOut, cancelled,
                stdoutSha, stderrSha, generated, receipt, workerDiagnostic, sandboxChildExitCode);
        }
        finally
        {
            if (supervisor is not null)
            {
                try { KillCgroup(cgroupPath); } catch { }
                TryKillProcessTree(supervisor);
                try { await supervisor.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
                catch (TimeoutException) { }
            }
            bool cgroupEmpty = !cgroupCreated;
            if (cgroupCreated)
            {
                try { KillCgroup(cgroupPath); } catch { }
                try { cgroupEmpty = await WaitForCgroupEmptyAsync(cgroupPath, TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
                catch { }
            }
            if (capture is not null)
                try { await capture.Completion.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
                catch { }
            supervisor?.Dispose();
            if (cgroupEmpty)
            {
                if (cgroupCreated) TryRemoveDirectory(cgroupPath);
                TryRemoveDirectory(stagePath);
            }
        }
    }

    private static Process StartSupervisor(string cgroupPath, string inputRoot,
        RoslynGeneratorSandboxRequest request, BoundedCapture capture, string bubblewrapPath,
        string hostRuntimeRoot, string hostDriverRoot, Action overflow)
    {
        string runtime = "/opt/cw-runtime";
        string driver = "/opt/cw-driver";
        var bwrap = new List<string>
        {
            "--unshare-user", "--unshare-pid", "--unshare-net", "--unshare-ipc", "--unshare-uts",
            "--new-session", "--die-with-parent", "--disable-userns", "--uid", "65534", "--gid", "65534",
            "--cap-drop", "ALL", "--clearenv", "--setenv", "PATH", "/usr/bin:/bin",
            "--setenv", "DOTNET_ROOT", runtime, "--setenv", "DOTNET_CLI_HOME", "/tmp/dotnet-home",
            "--setenv", "HOME", "/tmp", "--setenv", "DOTNET_NOLOGO", "1",
            "--setenv", "DOTNET_CLI_TELEMETRY_OPTOUT", "1", "--setenv", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1",
            // Captured Windows SDK analyzer inputs can contain a ReadyToRun native header.
            // Disable loading that platform-specific image so the pinned IL is used cross-runtime.
            "--setenv", "COMPlus_ReadyToRun", "0",
            "--setenv", "CW_ROSLYN_PIN", request.Roslyn.Sha256,
            "--proc", "/proc", "--dev", "/dev", "--size", PrivateTmpBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--tmpfs", "/tmp", "--dir", "/tmp/dotnet-home", "--dir", "/opt",
            "--dir", runtime, "--dir", driver,
            "--dir", "/usr", "--dir", "/usr/lib", "--dir", "/usr/lib/x86_64-linux-gnu",
            "--dir", "/usr/bin", "--dir", "/lib64", "--symlink", "usr/lib", "/lib",
            "--ro-bind", "/usr/lib/x86_64-linux-gnu", "/usr/lib/x86_64-linux-gnu",
            "--ro-bind", "/usr/bin/unshare", "/usr/bin/unshare",
            "--ro-bind", "/usr/bin/sleep", "/usr/bin/sleep",
            "--ro-bind", "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2", "/lib64/ld-linux-x86-64.so.2",
            "--ro-bind", hostRuntimeRoot, runtime, "--ro-bind", hostDriverRoot, driver,
            "--ro-bind", inputRoot, "/input", "--chdir", "/tmp", "--",
            Path.Combine(runtime, "dotnet"), Path.Combine(driver, WorkerAssemblyName), "--worker", "/input/request.json"
        };
        var info = new ProcessStartInfo(Path.Combine(hostRuntimeRoot, "dotnet"))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        info.ArgumentList.Add(Path.Combine(hostDriverRoot, WorkerAssemblyName));
        info.ArgumentList.Add("--supervisor");
        info.ArgumentList.Add(cgroupPath);
        info.ArgumentList.Add(bubblewrapPath);
        foreach (string arg in bwrap) info.ArgumentList.Add(arg);
        info.Environment.Clear();
        info.Environment["DOTNET_ROOT"] = hostRuntimeRoot;
        info.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        try
        {
            if (!process.Start()) throw Refuse("CW-ROS-SANDBOX-START", "Supervisor could not start.");
            capture.Start(process.StandardOutput.BaseStream, process.StandardError.BaseStream, overflow);
            return process;
        }
        catch
        {
            TryKillProcessTree(process);
            try { process.WaitForExit(5_000); } catch { }
            process.Dispose();
            throw;
        }
    }

    private static (string Root, SandboxWireManifest Manifest) StageInputs(string stagePath,
        RoslynGeneratorSandboxRequest request)
    {
        string inputRoot = Path.Combine(stagePath, "input");
        Directory.CreateDirectory(inputRoot);
        var inputRows = new List<SandboxWireInput>();
        WriteBlob(request.Profile);
        WriteFiles(request.Sources);
        WriteFiles(request.References);
        WriteFiles(request.Analyzers);
        WriteFiles(request.AnalyzerDependencies);
        WriteFiles(request.AdditionalFiles);
        WriteFiles(request.AnalyzerConfigs);
        WriteFiles(request.EmbeddedFiles);
        var manifest = new SandboxWireManifest(SandboxWireSchemas.Manifest, request.RequestDigest,
            request.Profile.SandboxRelativePath, request.Profile.Sha256,
            request.Sources.Select(ToWire).ToArray(), request.References.Select(ToWire).ToArray(),
            request.Analyzers.Select(ToWire).ToArray(), request.AnalyzerDependencies.Select(ToWire).ToArray(),
            request.AdditionalFiles.Select(ToWire).ToArray(),
            request.AnalyzerConfigs.Select(ToWire).ToArray(),
            request.EmbeddedFiles.Select(ToWire).ToArray(),
            request.Limits.MaxGeneratedSourceBytes, request.Limits.MaxGeneratedSourceCount);
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
        if (manifestBytes.Length > 16 * 1024 * 1024)
            throw Refuse("CW-ROS-SANDBOX-MANIFEST", "Frozen request manifest exceeds 16 MiB.");
        string manifestPath = Path.Combine(inputRoot, "request.json");
        File.WriteAllBytes(manifestPath, manifestBytes);
        SetFileMode(manifestPath, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        SetTreeReadOnly(inputRoot);
        return (inputRoot, manifest);

        SandboxWireInput ToWire(RoslynSandboxBlob blob) => new(blob.SandboxRelativePath, blob.Sha256, blob.VirtualPath);
        void WriteFiles(IEnumerable<RoslynSandboxBlob> files)
        {
            foreach (RoslynSandboxBlob blob in files) WriteBlob(blob);
        }
        void WriteBlob(RoslynSandboxBlob blob)
        {
            string path = Path.GetFullPath(Path.Combine(inputRoot, blob.SandboxRelativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(inputRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw Refuse("CW-ROS-SANDBOX-PATH", "Input path escaped private stage.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) || Directory.Exists(path))
                throw Refuse("CW-ROS-SANDBOX-PATH", "Duplicate staged input path.");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                blob.WriteTo(stream);
            SetFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            inputRows.Add(ToWire(blob));
        }
    }

    private RoslynSandboxIsolationReceipt CreateReceipt(RoslynGeneratorSandboxRequest request,
        CgroupActual actual, CgroupBudgetSnapshot before, CgroupBudgetSnapshot after,
        string hostBudgetSha256, bool hierarchyStable, long wallTimeMs, long outputBytes,
        bool attached, bool reaped, bool outputVerified, bool completed) =>
        new RoslynSandboxIsolationReceipt(
            RoslynSandboxReceiptVerifier.ReceiptSchema, request.RequestDigest,
            request.Roslyn.Sha256, request.Runtime.Sha256, request.Driver.Sha256,
            Environment.MachineName, ReadKernelRelease(),
            true, true, true, true, true, true, true, true, true, true, true,
            actual.ControllersVerified, attached, reaped, reaped,
            actual.CpuQuota, actual.CpuPeriod, actual.MemoryMax, actual.PidsMax,
            Math.Max(0, wallTimeMs), Math.Max(0, outputBytes),
            outputBytes <= request.Limits.MaxOutputBytes, outputVerified, completed)
        {
            CgroupHierarchyComplete = hierarchyStable,
            CgroupHierarchySha256 = after.Effective.HierarchySha256,
            HostBudgetAttestationSha256 = hostBudgetSha256,
            EffectiveCpuQuotaMicros = after.Effective.CpuQuotaMicros,
            EffectiveCpuPeriodMicros = after.Effective.CpuPeriodMicros,
            EffectiveMemoryMaxBytes = after.Effective.MemoryMaxBytes,
            EffectivePidsMax = after.Effective.PidsMax,
            MemoryCurrentBytes = after.MemoryCurrentBytes,
            MemoryOomKillEventsBefore = before.OomKillEvents,
            MemoryOomKillEventsAfter = after.OomKillEvents
        };

    private void RequireRequestPins(RoslynGeneratorSandboxRequest request)
    {
        if (!PinMatches(request.Roslyn.Sha256, _options.ExpectedRoslyn) ||
            !PinMatches(request.Runtime.Sha256, _options.ExpectedRuntime) ||
            !PinMatches(request.Driver.Sha256, _options.ExpectedDriver))
            throw Refuse("CW-ROS-SANDBOX-PIN", "Request pins differ from host-approved component pins.");
    }

    private static bool PinMatches(string actual, RoslynSandboxPin pin) =>
        string.Equals(actual, pin.Sha256, StringComparison.OrdinalIgnoreCase);

    private static void ValidateConfiguredRoots(LinuxRoslynSandboxHostOptions options)
    {
        RequireCanonicalDirectory(options.RuntimeRoot, "runtime");
        RequireCanonicalDirectory(options.DriverRoot, "driver");
        RequireCanonicalDirectory(options.DelegatedCgroupRoot, "cgroup delegation");
        RequireCanonicalDirectory(options.PrivateStagingRoot, "staging");
        RequireCanonicalFile(options.BubblewrapPath, "bubblewrap");
        if (options.DriverAssemblyName != WorkerAssemblyName)
            throw Refuse("CW-ROS-SANDBOX-PATH", "Driver assembly name must match the fixed worker.");
        RequireShaPin(options.ExpectedRoslyn);
        RequireShaPin(options.ExpectedRuntime);
        RequireShaPin(options.ExpectedDriver);
        RequireCanonicalFile(Path.Combine(options.DriverRoot, options.DriverAssemblyName), "driver assembly");
        ValidateTrustedExecutable(options.BubblewrapPath);
    }

    private static CgroupV2HierarchyPathResolution ValidateCgroupParent(string root)
    {
        string filesystem = "/sys/fs/cgroup";
        string controllersPath = Path.Combine(root, "cgroup.controllers");
        string subtreePath = Path.Combine(root, "cgroup.subtree_control");
        if (!File.Exists(Path.Combine(filesystem, "cgroup.controllers")) ||
            !File.ReadAllText(Path.Combine(filesystem, "cgroup.controllers")).Contains("memory", StringComparison.Ordinal) ||
            !File.Exists(controllersPath) || !File.Exists(subtreePath))
            throw Refuse("CW-ROS-SANDBOX-CGROUP", "Unified cgroup v2 and delegated controller files are required.");
        string[] available = File.ReadAllText(controllersPath).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string[] enabled = File.ReadAllText(subtreePath).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        foreach (string control in new[] { "cpu", "memory", "pids" })
            if (!available.Contains(control, StringComparer.Ordinal) || !enabled.Contains(control, StringComparer.Ordinal))
                throw Refuse("CW-ROS-SANDBOX-CGROUP", "Delegated cgroup subtree must expose and enable cpu/memory/pids.");
        if (!File.Exists(Path.Combine(root, "cgroup.kill")) ||
            (File.GetUnixFileMode(root) & (UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) == 0)
            throw Refuse("CW-ROS-SANDBOX-CGROUP", "Cgroup subtree is not writable or lacks cgroup.kill.");

        CgroupV2HierarchyPathResolution hierarchy;
        try
        {
            hierarchy = CgroupV2HierarchyPathResolver.Resolve(
                File.ReadAllText("/proc/self/cgroup"), File.ReadAllText("/proc/self/mountinfo"));
        }
        catch (IOException) { throw Refuse("CW-ROS-SANDBOX-CGROUP", "Cannot read cgroup membership and mountinfo."); }
        if (!hierarchy.Resolved || hierarchy.Mount is null || hierarchy.VisibleLeafPath is null)
            throw Refuse("CW-ROS-SANDBOX-CGROUP", "Cgroup membership cannot be mapped to exactly one visible cgroup2 mount: " + hierarchy.Error);
        string mountPoint = Path.GetFullPath(hierarchy.Mount.MountPoint);
        string delegated = Path.GetFullPath(root);
        string relative = Path.GetRelativePath(mountPoint, delegated);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
            throw Refuse("CW-ROS-SANDBOX-CGROUP", "Delegated cgroup root is outside the resolved cgroup2 mount.");
        RequireNoCgroupSymlinkAncestors(delegated, mountPoint);
        return hierarchy;
    }

    private static CgroupBudgetSnapshot ReadCgroupBudgetSnapshot(string childCgroup,
        string mountPoint, CgroupV2HostBudgetAttestation hostBudget, string attestationSha256)
    {
        string child = Path.GetFullPath(childCgroup);
        string mount = Path.GetFullPath(mountPoint);
        string relative = Path.GetRelativePath(mount, child);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            Path.IsPathRooted(relative))
            throw Refuse("CW-ROS-SANDBOX-CGROUP", "Created cgroup escaped its resolved cgroup2 mount.");
        RequireNoCgroupSymlinkAncestors(child, mount);

        var visibleLeafToRoot = new List<CgroupV2LimitSample>();
        for (string path = child;;)
        {
            visibleLeafToRoot.Add(ReadCgroupLimitSample(path));
            if (string.Equals(path, mount, StringComparison.Ordinal)) break;
            string? parent = Path.GetDirectoryName(path);
            if (parent is null || parent == path)
                throw Refuse("CW-ROS-SANDBOX-CGROUP", "Cgroup ancestor walk failed before reaching the mount root.");
            path = parent;
        }
        visibleLeafToRoot.Reverse();
        var samples = new List<CgroupV2LimitSample>(visibleLeafToRoot.Count + 1)
        {
            new("/host-attested/" + attestationSha256,
                hostBudget.EffectiveCpuQuotaMicros, hostBudget.EffectiveCpuPeriodMicros,
                hostBudget.EffectiveMemoryMaxBytes, hostBudget.EffectivePidsMax)
        };
        samples.AddRange(visibleLeafToRoot);
        CgroupV2EffectiveLimitResult effective = CgroupV2EffectiveLimits.Reduce(samples);
        long current = ReadNonNegativeLong(Path.Combine(child, "memory.current"), "memory.current");
        long oomKillEvents = 0;
        try
        {
            foreach (CgroupV2LimitSample visible in visibleLeafToRoot)
                oomKillEvents = checked(oomKillEvents + ReadMemoryOomKillEvents(Path.Combine(visible.Path, "memory.events")));
        }
        catch (OverflowException) { throw Refuse("CW-ROS-SANDBOX-CGROUP", "Ancestor memory.events counter sum overflowed."); }

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Convert.FromHexString(effective.HierarchySha256));
        AppendHash(hash, CgroupV2HostBudgetAttestationLoader.ReadCgroupNamespace());
        AppendHash(hash, hostBudget.HostId);
        AppendHash(hash, hostBudget.MountRoot);
        AppendHash(hash, hostBudget.MountPoint);
        AppendHash(hash, hostBudget.DelegatedCgroupRoot);
        string hierarchySha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        effective = effective with { HierarchySha256 = hierarchySha };
        return new CgroupBudgetSnapshot(effective, current, oomKillEvents);
    }

    private static CgroupV2LimitSample ReadCgroupLimitSample(string path)
    {
        try
        {
            string[] cpu = File.ReadAllText(Path.Combine(path, "cpu.max"))
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (cpu.Length != 2) throw Refuse("CW-ROS-SANDBOX-CGROUP", "Malformed ancestor cpu.max.");
            long cpuQuota = ParseLimit(cpu[0], "cpu.max", CgroupV2LimitSample.Unlimited);
            long cpuPeriod = long.Parse(cpu[1], System.Globalization.CultureInfo.InvariantCulture);
            long memory = ParseLimit(File.ReadAllText(Path.Combine(path, "memory.max")).Trim(),
                "memory.max", CgroupV2LimitSample.Unlimited);
            long pids = ParseLimit(File.ReadAllText(Path.Combine(path, "pids.max")).Trim(),
                "pids.max", CgroupV2LimitSample.UnlimitedPids);
            if (pids > int.MaxValue) throw Refuse("CW-ROS-SANDBOX-CGROUP", "pids.max exceeds supported range.");
            return new CgroupV2LimitSample(path, cpuQuota, cpuPeriod, memory, (int)pids);
        }
        catch (InvalidOperationException) { throw; }
        catch (Exception error) when (error is IOException or FormatException or OverflowException or IndexOutOfRangeException)
        { throw Refuse("CW-ROS-SANDBOX-CGROUP", "Failed to read an ancestor cgroup controller limit."); }
    }

    private static long ParseLimit(string value, string controller, long unlimited) =>
        value == "max" ? unlimited : long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static long ReadNonNegativeLong(string path, string controller)
    {
        try
        {
            long value = long.Parse(File.ReadAllText(path).Trim(), System.Globalization.CultureInfo.InvariantCulture);
            if (value < 0) throw Refuse("CW-ROS-SANDBOX-CGROUP", $"Invalid {controller} value.");
            return value;
        }
        catch (InvalidOperationException) { throw; }
        catch (Exception error) when (error is IOException or FormatException or OverflowException)
        { throw Refuse("CW-ROS-SANDBOX-CGROUP", $"Failed to read {controller}."); }
    }

    private static long ReadMemoryOomKillEvents(string path)
    {
        try
        {
            string? row = File.ReadLines(path).SingleOrDefault(line =>
                line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == "oom_kill");
            string[] fields = row?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (fields.Length != 2) throw Refuse("CW-ROS-SANDBOX-CGROUP", "memory.events lacks a unique oom_kill counter.");
            return long.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException error) when (!error.Message.StartsWith("CW-ROS-SANDBOX-CGROUP:", StringComparison.Ordinal))
        { throw Refuse("CW-ROS-SANDBOX-CGROUP", "memory.events contains duplicate oom_kill rows."); }
        catch (Exception error) when (error is IOException or FormatException or OverflowException)
        { throw Refuse("CW-ROS-SANDBOX-CGROUP", "Failed to read memory.events oom_kill counter."); }
    }

    private static void RequireNoCgroupSymlinkAncestors(string path, string mountPoint)
    {
        string current = Path.GetFullPath(path);
        string mount = Path.GetFullPath(mountPoint);
        while (true)
        {
            DirectoryInfo info = new(current);
            if (info.LinkTarget is not null)
                throw Refuse("CW-ROS-SANDBOX-CGROUP", "Linked cgroup ancestor is forbidden.");
            if (string.Equals(current, mount, StringComparison.Ordinal)) return;
            string? parent = Path.GetDirectoryName(current);
            if (parent is null || parent == current)
                throw Refuse("CW-ROS-SANDBOX-CGROUP", "Cgroup ancestor walk did not reach mount point.");
            current = parent;
        }
    }

    private static void AppendHash(IncrementalHash hash, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    private static void PrepareCgroup(string cgroup, RoslynSandboxLimits limits)
    {
        WriteControl(cgroup, "cpu.max", $"{limits.MaxCpuQuotaMicros} {limits.MaxCpuPeriodMicros}");
        WriteControl(cgroup, "memory.max", limits.MaxMemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        WriteControl(cgroup, "memory.swap.max", "0");
        WriteControl(cgroup, "pids.max", limits.MaxProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _ = ReadActualCgroup(cgroup);
    }

    private static CgroupActual ReadActualCgroup(string cgroup)
    {
        try
        {
            string[] cpu = File.ReadAllText(Path.Combine(cgroup, "cpu.max")).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return new CgroupActual(true,
                long.Parse(cpu[0], System.Globalization.CultureInfo.InvariantCulture),
                long.Parse(cpu[1], System.Globalization.CultureInfo.InvariantCulture),
                long.Parse(File.ReadAllText(Path.Combine(cgroup, "memory.max")).Trim(), System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(File.ReadAllText(Path.Combine(cgroup, "pids.max")).Trim(), System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is IOException or FormatException or IndexOutOfRangeException)
        { throw Refuse("CW-ROS-SANDBOX-CGROUP", "Failed to read enforced cgroup limits."); }
    }

    private static async Task<bool> WaitForCgroupEmptyAsync(string cgroup, TimeSpan timeout)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            try
            {
                string events = File.ReadAllText(Path.Combine(cgroup, "cgroup.events"));
                if (events.Split('\n').Any(x => x.Trim() == "populated 0")) return true;
            }
            catch (IOException) { return false; }
            await Task.Delay(25).ConfigureAwait(false);
        }
        return false;
    }

    private static void WriteControl(string cgroup, string file, string value)
    {
        string path = Path.Combine(cgroup, file);
        if (!File.Exists(path)) throw Refuse("CW-ROS-SANDBOX-CGROUP", $"Required cgroup control missing: {file}.");
        File.WriteAllText(path, value);
        if (File.ReadAllText(path).Trim() != value)
            throw Refuse("CW-ROS-SANDBOX-CGROUP", $"Kernel did not apply cgroup control: {file}.");
    }

    private static void KillCgroup(string cgroup)
    {
        string path = Path.Combine(cgroup, "cgroup.kill");
        if (File.Exists(path)) File.WriteAllText(path, "1");
    }

    private static void TryKillProcessTree(Process process)
    { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { } }

    private static bool TryReadWorkerOutput(byte[] stdout, RoslynGeneratorSandboxRequest request,
        out SandboxWireOutput? output, out ImmutableArray<RoslynGeneratedSource> sources)
    {
        // This validates only the returned frame and byte hashes. A hostile generator shares the
        // worker process and can forge stdout/terminate it; this is not proof GeneratorDriver returned.
        output = null;
        sources = [];
        try
        {
            string text = new UTF8Encoding(false, true).GetString(stdout);
            string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            string[] frames = lines.Where(line => line.StartsWith(SandboxWireSchemas.OutputPrefix, StringComparison.Ordinal)).ToArray();
            if (frames.Length != 1) return false;
            output = JsonSerializer.Deserialize<SandboxWireOutput>(
                frames[0][SandboxWireSchemas.OutputPrefix.Length..], new JsonSerializerOptions
                { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 32 });
            if (output is null || output.Schema != SandboxWireSchemas.Output ||
                output.RequestDigest != request.RequestDigest || output.RoslynPinSha256 != request.Roslyn.Sha256 ||
                output.GeneratedSources is null || output.GeneratedSources.Length > request.Limits.MaxGeneratedSourceCount)
                return false;
            var result = ImmutableArray.CreateBuilder<RoslynGeneratedSource>();
            long total = 0;
            foreach (SandboxWireGenerated item in output.GeneratedSources)
            {
                byte[] bytes = Convert.FromBase64String(item.ContentBase64);
                total += bytes.Length;
                if (total > request.Limits.MaxGeneratedSourceBytes || !string.Equals(Sha(bytes), item.Sha256, StringComparison.Ordinal))
                    return false;
                result.Add(new RoslynGeneratedSource(item.HintName, bytes, item.Sha256,
                    item.GeneratorTypeIdentity, item.AnalyzerPath, item.AnalyzerSha256));
            }
            sources = result.ToImmutable();
            return true;
        }
        catch (Exception error) when (error is DecoderFallbackException or JsonException or FormatException or ArgumentException)
        { return false; }
    }

    internal static string HashRoslynAssemblies(string root)
        => RoslynSandboxComponentPins.ComputeRoslynAssembliesSha256(root);

    private static string HashDriver(string root, string bwrapPath)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendTree(hash, root);
        AppendEntry(hash, "bwrap/" + Path.GetFileName(bwrapPath), File.ReadAllBytes(bwrapPath));
        AppendTree(hash, "/usr/lib/x86_64-linux-gnu");
        foreach (string helper in new[] { "/usr/bin/unshare", "/usr/bin/sleep", "/usr/bin/chmod",
                     "/usr/bin/cw-cgroup-dir", "/usr/bin/dash", "/usr/bin/rmdir",
                     "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2" })
            AppendEntry(hash, "host-helper/" + Path.GetFileName(helper), File.ReadAllBytes(helper));
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static string HashTree(string root)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendTree(hash, root);
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AppendTree(IncrementalHash hash, string root)
    {
        var info = new DirectoryInfo(root);
        if (!info.Exists || info.LinkTarget is not null) throw Refuse("CW-ROS-SANDBOX-PATH", "Component tree is absent or linked.");
        UnixFileMode rootMode = File.GetUnixFileMode(root);
        if ((rootMode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            throw Refuse("CW-ROS-SANDBOX-PIN", "Component root is group/world-writable.");
        var entries = new List<FileSystemInfo>();
        var pending = new Stack<DirectoryInfo>();
        pending.Push(info);
        while (pending.Count > 0)
        {
            DirectoryInfo directory = pending.Pop();
            foreach (FileSystemInfo child in directory.EnumerateFileSystemInfos())
            {
                entries.Add(child);
                if (child.LinkTarget is null && child is DirectoryInfo childDirectory)
                    pending.Push(childDirectory);
                if (entries.Count > 20_000)
                    throw Refuse("CW-ROS-SANDBOX-PIN", "Component tree file count outside limits.");
            }
        }
        entries = entries.OrderBy(x => Path.GetRelativePath(root, x.FullName).Replace(Path.DirectorySeparatorChar, '/'), StringComparer.Ordinal).ToList();
        if (entries.Count is < 1 or > 20_000) throw Refuse("CW-ROS-SANDBOX-PIN", "Component tree file count outside limits.");
        foreach (FileSystemInfo entry in entries)
        {
            string relative = Path.GetRelativePath(root, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
            UnixFileMode mode = File.GetUnixFileMode(entry.FullName);
            string? linkTarget = entry.LinkTarget;
            // POSIX symlink mode bits are conventionally 0777 and do not grant write access to
            // the link target. The pinned target text is hashed below; apply the writable-mode
            // policy only to actual files and directories.
            if (linkTarget is null && (mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                throw Refuse("CW-ROS-SANDBOX-PIN", "Pinned component tree contains group/world-writable content.");
            if (linkTarget is string target)
                AppendEntry(hash, "link/" + relative + "/mode=" + ((int)mode).ToString("x", System.Globalization.CultureInfo.InvariantCulture), Encoding.UTF8.GetBytes(target));
            else if (entry is DirectoryInfo)
                AppendEntry(hash, "dir/" + relative + "/mode=" + ((int)mode).ToString("x", System.Globalization.CultureInfo.InvariantCulture), ReadOnlySpan<byte>.Empty);
            else if (entry is FileInfo file)
                AppendEntry(hash, "file/" + relative + "/mode=" + ((int)mode).ToString("x", System.Globalization.CultureInfo.InvariantCulture), File.ReadAllBytes(file.FullName));
        }
    }

    private static void AppendEntry(IncrementalHash hash, string name, ReadOnlySpan<byte> bytes)
    {
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        Span<byte> size = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(size, nameBytes.Length);
        hash.AppendData(size); hash.AppendData(nameBytes);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(size, bytes.Length);
        hash.AppendData(size); hash.AppendData(bytes);
        hash.AppendData(SHA256.HashData(bytes));
    }

    private static void ValidateTrustedExecutable(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.LinkTarget is not null)
            throw Refuse("CW-ROS-SANDBOX-PATH", "Trusted executable absent or linked.");
        UnixFileMode mode = File.GetUnixFileMode(path);
        if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0 ||
            (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) == 0)
            throw Refuse("CW-ROS-SANDBOX-PIN", "Trusted executable permissions are not qualified.");
    }

    private static void ValidateCanonicalPathChain(string path)
    {
        string full = Path.GetFullPath(path);
        string cursor = full;
        while (true)
        {
            FileSystemInfo info = Directory.Exists(cursor) ? new DirectoryInfo(cursor) : new FileInfo(cursor);
            if (info.LinkTarget is not null) throw Refuse("CW-ROS-SANDBOX-PATH", "Symlink in trusted path chain.");
            string? parent = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(parent) || parent == cursor) break;
            cursor = parent;
        }
    }

    private static void RequireCanonicalDirectory(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || !Directory.Exists(path))
            throw Refuse("CW-ROS-SANDBOX-PATH", $"Canonical existing {label} directory required.");
        ValidateCanonicalPathChain(path);
        if (label == "staging" &&
            (File.GetUnixFileMode(path) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            throw Refuse("CW-ROS-SANDBOX-PATH", "Private staging root may not be group/world-writable.");
    }

    private static void RequireCanonicalFile(string path, string label)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || !File.Exists(path))
            throw Refuse("CW-ROS-SANDBOX-PATH", $"Canonical existing {label} file required.");
        ValidateCanonicalPathChain(path);
    }

    private static void RequireShaPin(RoslynSandboxPin pin)
    {
        if (pin.Sha256 is not { Length: 64 } || !pin.Sha256.All(c =>
            c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
            throw Refuse("CW-ROS-SANDBOX-PIN", "Host expected SHA pin malformed.");
    }

    private static void SetDirectoryMode(string path, UnixFileMode mode) => File.SetUnixFileMode(path, mode);
    private static void SetFileMode(string path, UnixFileMode mode) => File.SetUnixFileMode(path, mode);

    private static void SetTreeReadOnly(string root)
    {
        foreach (string directory in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
            SetDirectoryMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        SetDirectoryMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
    }

    private static void TryRemoveDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                try { File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
            foreach (string directory in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                try { File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); } catch { }
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(path, recursive: true);
        }
        catch { }
    }

    private static string ReadKernelRelease()
    {
        try { return File.ReadAllText("/proc/sys/kernel/osrelease").Trim(); }
        catch { return "unknown"; }
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static string? ExtractWorkerDiagnostic(ReadOnlySpan<byte> stderr)
    {
        const string diagnosticPrefix = "CW-ROS-SANDBOX-WORKER-DIAG:";
        const string stagePrefix = "CW-ROS-SANDBOX-WORKER-STAGE:";
        string text = Encoding.UTF8.GetString(stderr[..Math.Min(stderr.Length, 16 * 1024)]);
        string[] lines = text.Split('\n').Select(value => value.Trim()).ToArray();
        string? line = lines.FirstOrDefault(value => value.StartsWith(diagnosticPrefix, StringComparison.Ordinal));
        string prefix = diagnosticPrefix;
        if (line is null)
        {
            line = lines.LastOrDefault(value => value.StartsWith(stagePrefix, StringComparison.Ordinal));
            prefix = stagePrefix;
        }
        if (line is null) return null;
        string token = line[prefix.Length..];
        // Diagnostic dependency names are reduced to assembly simple names in the worker;
        // normalize any unexpected bytes as well so the bounded marker remains observable.
        if (token.Length > 256) return "oversize-diagnostic-marker";
        return new string(token.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':' or '=' or ';' ? c : '_').ToArray());
    }
    private static int? ExtractSandboxChildExitCode(ReadOnlySpan<byte> stdout)
    {
        const string prefix = "CW-ROS-SUPERVISOR-BWRAP-EXIT:";
        string text = Encoding.UTF8.GetString(stdout[..Math.Min(stdout.Length, 16 * 1024)]);
        string? line = text.Split('\n').Select(value => value.Trim()).FirstOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal));
        if (line is null) return null;
        return int.TryParse(line.AsSpan(prefix.Length), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out int code) && code is >= 0 and <= 255 ? code : null;
    }
    private static InvalidOperationException Refuse(string code, string message) => new(code + ": " + message);
    private sealed record CgroupActual(bool ControllersVerified, long CpuQuota, long CpuPeriod, long MemoryMax, int PidsMax);
    private sealed record CgroupBudgetSnapshot(CgroupV2EffectiveLimitResult Effective,
        long MemoryCurrentBytes, long OomKillEvents);

    private sealed class BoundedCapture(long maximumBytes)
    {
        private readonly MemoryStream _stdout = new();
        private readonly MemoryStream _stderr = new();
        private Task _completion = Task.CompletedTask;
        private long _captured;
        public byte[] StandardOutputBytes => _stdout.ToArray();
        public byte[] StandardErrorBytes => _stderr.ToArray();
        public string StandardOutput => Encoding.UTF8.GetString(_stdout.GetBuffer(), 0, (int)_stdout.Length);
        public Task Completion => _completion;

        public void Start(Stream stdout, Stream stderr, Action overflow)
        {
            _completion = Task.WhenAll(Pump(stdout, _stdout, overflow), Pump(stderr, _stderr, overflow));
        }

        private async Task Pump(Stream source, MemoryStream destination, Action overflow)
        {
            byte[] buffer = new byte[8192];
            while (true)
            {
                int read = await source.ReadAsync(buffer).ConfigureAwait(false);
                if (read == 0) return;
                long total = Interlocked.Add(ref _captured, read);
                int allowed = (int)Math.Max(0, Math.Min(read, maximumBytes - (total - read)));
                if (allowed > 0) await destination.WriteAsync(buffer.AsMemory(0, allowed)).ConfigureAwait(false);
                if (total > maximumBytes) { overflow(); return; }
            }
        }
    }
}

