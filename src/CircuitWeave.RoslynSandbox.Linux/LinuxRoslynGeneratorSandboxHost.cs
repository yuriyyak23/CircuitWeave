using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CircuitWeave.RoslynSandbox;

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
    RoslynSandboxPin ExpectedDriver);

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

        ValidateCgroupParent(_options.DelegatedCgroupRoot);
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
            bool attached = capture.StandardOutput.StartsWith(AttachMarker, StringComparison.Ordinal);
            int exitCode = supervisor.HasExited ? supervisor.ExitCode : -1;
            byte[] stdout = capture.StandardOutputBytes;
            byte[] stderr = capture.StandardErrorBytes;
            string stdoutSha = Sha(stdout);
            string stderrSha = Sha(stderr);
            SandboxWireOutput? wireOutput = null;
            ImmutableArray<RoslynGeneratedSource> generated = [];
            bool outputVerified = Volatile.Read(ref outputOverflow) == 0 && TryReadWorkerOutput(stdout, request, out wireOutput, out generated);
            bool completedSuccessfully = attached && Volatile.Read(ref outputOverflow) == 0 && !timedOut && !cancelled &&
                exitCode == 0 && descendantsReaped && outputVerified;
            RoslynSandboxIsolationReceipt receipt = CreateReceipt(request, actual, elapsed.ElapsedMilliseconds,
                stdout.Length + (long)stderr.Length, attached, descendantsReaped, outputVerified, completedSuccessfully);
            return new RoslynGeneratorSandboxResult(request.RequestDigest, exitCode, timedOut, cancelled,
                stdoutSha, stderrSha, generated, receipt);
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
            "--setenv", "CW_ROSLYN_PIN", request.Roslyn.Sha256,
            "--setenv", "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", "1",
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
        WriteFiles(request.AdditionalFiles);
        var manifest = new SandboxWireManifest(SandboxWireSchemas.Manifest, request.RequestDigest,
            request.Profile.SandboxRelativePath, request.Profile.Sha256,
            request.Sources.Select(ToWire).ToArray(), request.References.Select(ToWire).ToArray(),
            request.Analyzers.Select(ToWire).ToArray(), request.AdditionalFiles.Select(ToWire).ToArray(),
            request.Limits.MaxGeneratedSourceBytes, request.Limits.MaxGeneratedSourceCount);
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
        if (manifestBytes.Length > 16 * 1024 * 1024)
            throw Refuse("CW-ROS-SANDBOX-MANIFEST", "Frozen request manifest exceeds 16 MiB.");
        string manifestPath = Path.Combine(inputRoot, "request.json");
        File.WriteAllBytes(manifestPath, manifestBytes);
        SetFileMode(manifestPath, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        SetTreeReadOnly(inputRoot);
        return (inputRoot, manifest);

        SandboxWireInput ToWire(RoslynSandboxBlob blob) => new(blob.SandboxRelativePath, blob.Sha256);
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
            byte[] bytes = blob.Bytes;
            if (!string.Equals(Sha(bytes), blob.Sha256, StringComparison.Ordinal))
                throw Refuse("CW-ROS-SANDBOX-DRIFT", "Frozen input SHA changed during staging.");
            File.WriteAllBytes(path, bytes);
            SetFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            inputRows.Add(ToWire(blob));
        }
    }

    private RoslynSandboxIsolationReceipt CreateReceipt(RoslynGeneratorSandboxRequest request,
        CgroupActual actual, long wallTimeMs, long outputBytes, bool attached, bool reaped,
        bool outputVerified, bool completed) => new(
        RoslynSandboxReceiptVerifier.ReceiptSchema, request.RequestDigest,
        request.Roslyn.Sha256, request.Runtime.Sha256, request.Driver.Sha256,
        Environment.MachineName, ReadKernelRelease(),
        true, true, true, true, true, true, true, true, true, true, true,
        actual.ControllersVerified, attached, reaped, reaped,
        actual.CpuQuota, actual.CpuPeriod, actual.MemoryMax, actual.PidsMax,
        Math.Max(0, wallTimeMs), Math.Max(0, outputBytes),
        outputBytes <= request.Limits.MaxOutputBytes, outputVerified, completed);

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

    private static void ValidateCgroupParent(string root)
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
                result.Add(new RoslynGeneratedSource(item.HintName, bytes, item.Sha256));
            }
            sources = result.ToImmutable();
            return true;
        }
        catch (Exception error) when (error is DecoderFallbackException or JsonException or FormatException or ArgumentException)
        { return false; }
    }

    internal static string HashRoslynAssemblies(string root)
    {
        string[] files = ["Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll"];
        return HashNamedFiles(root, files);
    }

    private static string HashDriver(string root, string bwrapPath)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendTree(hash, root);
        AppendEntry(hash, "bwrap/" + Path.GetFileName(bwrapPath), File.ReadAllBytes(bwrapPath));
        AppendTree(hash, "/usr/lib/x86_64-linux-gnu");
        foreach (string helper in new[] { "/usr/bin/unshare", "/usr/bin/sleep", "/usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2" })
            AppendEntry(hash, "host-helper/" + Path.GetFileName(helper), File.ReadAllBytes(helper));
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static string HashTree(string root)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendTree(hash, root);
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static string HashNamedFiles(string root, IEnumerable<string> files)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in files.Order(StringComparer.Ordinal))
            AppendEntry(hash, file, File.ReadAllBytes(Path.Combine(root, file)));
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
            if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                throw Refuse("CW-ROS-SANDBOX-PIN", "Pinned component tree contains group/world-writable content.");
            if (entry.LinkTarget is string target)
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
    private static InvalidOperationException Refuse(string code, string message) => new(code + ": " + message);
    private sealed record CgroupActual(bool ControllersVerified, long CpuQuota, long CpuPeriod, long MemoryMax, int PidsMax);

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

