using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.Versioning;

namespace CircuitWeave.ToolBridge.External;

public sealed record PrototypeLinuxRtlCandidateRequestV2(
    string RequestedMode,
    string RunId,
    string RequestSha256,
    string SourceSha256,
    string SelectedSymbolSha256,
    byte[] MlirBytes,
    string CandidateOutputDirectory);

public sealed record PrototypeLinuxRtlCandidateReceiptV2(
    string Schema,
    string Qualification,
    string RequestedMode,
    string EffectiveMode,
    string RunId,
    string RequestSha256,
    string SourceSha256,
    string SelectedSymbolSha256,
    string MlirSha256,
    long MlirBytes,
    string ToolchainPackageArchiveSha256,
    string EmitterSha256,
    string BubblewrapSha256,
    string LauncherSha256,
    string OutputFile,
    string OutputSha256,
    long OutputBytes,
    string StdoutSha256,
    string StderrSha256,
    int ExitCode,
    string CgroupPath,
    string CpuMax,
    string MemoryMax,
    string PidsMax,
    string MemorySwapMax,
    string CgroupCleanup,
    string Isolation,
    string ProfileStatus,
    IReadOnlyList<string> ProvenanceGaps);

/// <summary>
/// Runs only an explicitly requested Prototype emitter profile. The profile and
/// result remain CandidateOnly; this helper does not qualify or publish artifacts.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class PrototypeLinuxRtlCandidateIsolationV2
{
    private const string CandidateSchema = "circuitweave.linux-rtl-candidate-request/v2";
    private const string ReceiptSchema = "circuitweave.linux-rtl-candidate-receipt/v2";
    private const string Mode = "Prototype";
    private const string LauncherScript = "printf '%s\\n' \"$$\" > \"$1/cgroup.procs\"; shift; exec \"$@\"";
    private static readonly SemaphoreSlim HostSlot = new(1, 1);

    [DllImport("libc", EntryPoint = "mount", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Mount(string? source, string target, string? fileSystemType, nuint flags, string? data);

    [DllImport("libc", EntryPoint = "umount2", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Umount2(string target, int flags);

    [DllImport("libc", EntryPoint = "rmdir", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Rmdir(string path);

    [DllImport("libc", EntryPoint = "geteuid", SetLastError = false)]
    private static extern uint GetEffectiveUserId();

    private const nuint MsNosuid = 2;
    private const nuint MsNodev = 4;
    private const nuint MsNoexec = 8;
    private const int MntDetach = 2;

    public async Task<PrototypeLinuxRtlCandidateReceiptV2> EmitAsync(
        PrototypeLinuxRtlCandidateProfileV2 profile,
        PrototypeLinuxRtlCandidateRequestV2 request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateRequest(profile, request);
        RequireLinuxHost(profile);
        byte[] mlirSnapshot = request.MlirBytes.ToArray();
        string mlirSha256 = Sha(mlirSnapshot);
        await HostSlot.WaitAsync(cancellationToken).ConfigureAwait(false);

        string hostRoot = "/run/cw-hwtool-v2";
        string runRoot = Path.Combine(hostRoot, Guid.NewGuid().ToString("N"));
        string inputPath = Path.Combine(runRoot, "design.mlir");
        string outputMount = Path.Combine(runRoot, "output");
        string? cgroupPath = null;
        bool cgroupParentCreated = false;
        bool outputMounted = false;
        try
        {
            RequireRootOwnedDirectory(hostRoot, allowCreate: true);
            Directory.CreateDirectory(runRoot);
            File.SetUnixFileMode(runRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllBytes(inputPath, mlirSnapshot);
            File.SetUnixFileMode(inputPath, UnixFileMode.UserRead);
            Directory.CreateDirectory(outputMount);
            File.SetUnixFileMode(outputMount, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            MountBoundedOutput(profile, outputMount);
            outputMounted = true;

            (cgroupPath, cgroupParentCreated) = CreateCgroup(profile);
            ToolInvocationResult execution;
            using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(profile.WallMilliseconds);
                try
                {
                    execution = await BuildPinnedBridge(profile).InvokeAsync(
                        BuildLauncherInvocation(profile, cgroupPath, inputPath, outputMount), timeout.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    KillCgroup(cgroupPath);
                    throw;
                }
                catch (Exception error) when (error is OperationCanceledException or TimeoutException)
                {
                    KillCgroup(cgroupPath);
                    throw Refuse("isolated emitter exceeded its cancellation or wall-time bound");
                }
            }

            if (!execution.Succeeded)
            {
                KillCgroup(cgroupPath);
                string stderr = execution.StandardError.Length <= 8192
                    ? execution.StandardError : execution.StandardError[..8192];
                throw Refuse($"isolated emitter failed or exceeded its bounded log capture (exit {execution.ExitCode}): {stderr}");
            }
            if (!IsEmpty(cgroupPath))
            {
                KillCgroup(cgroupPath);
                throw Refuse("emitter left a live process in its cgroup");
            }

            string[] entries = Directory.GetFileSystemEntries(outputMount);
            if (entries.Length != 1 || Path.GetFileName(entries[0]) != "candidate.sv" ||
                (File.GetAttributes(entries[0]) & FileAttributes.ReparsePoint) != 0)
                throw Refuse("emitter output inventory differs from the fixed one-file contract");
            FileInfo outputInfo = new(entries[0]);
            if (outputInfo.Length is < 1 || outputInfo.Length > profile.MaximumOutputBytes)
                throw Refuse("emitter output exceeds its byte limit");
            byte[] outputBytes = File.ReadAllBytes(entries[0]);
            if (outputBytes.LongLength != outputInfo.Length)
                throw Refuse("emitter output changed while being copied");
            string outputSha = Sha(outputBytes);
            var receipt = new PrototypeLinuxRtlCandidateReceiptV2(
                ReceiptSchema, "CandidateOnly", request.RequestedMode, Mode, request.RunId,
                request.RequestSha256, request.SourceSha256, request.SelectedSymbolSha256,
                mlirSha256, mlirSnapshot.LongLength, profile.PackageArchiveSha256,
                profile.EmitterSha256, profile.BubblewrapSha256, profile.LauncherSha256,
                "candidate.sv", outputSha, outputBytes.LongLength,
                execution.Audit?.StdoutSha256 ?? Sha(Encoding.UTF8.GetBytes(execution.StandardOutput)),
                execution.Audit?.StderrSha256 ?? Sha(Encoding.UTF8.GetBytes(execution.StandardError)), execution.ExitCode,
                cgroupPath, ReadCgroup(cgroupPath, "cpu.max"), ReadCgroup(cgroupPath, "memory.max"),
                ReadCgroup(cgroupPath, "pids.max"), ReadCgroup(cgroupPath, "memory.swap.max"),
                "PopulatedZeroAndRemoved", "cgroup-v2+bubblewrap", "Proposed", profile.ProvenanceGaps);
            PublishCandidateOutput(profile, request, outputBytes, receipt);
            return receipt;
        }
        finally
        {
            try
            {
                if (cgroupPath is not null)
                {
                    if (!IsEmpty(cgroupPath))
                    {
                        KillCgroup(cgroupPath);
                        WaitForEmpty(cgroupPath, TimeSpan.FromSeconds(5));
                    }
                    RemoveCgroup(cgroupPath, cgroupParentCreated, profile.CgroupParent);
                }
            }
            finally
            {
                try
                {
                    if (outputMounted) UnmountBoundedOutput(outputMount);
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(runRoot)) Directory.Delete(runRoot, recursive: true);
                    }
                    finally { HostSlot.Release(); }
                }
            }
        }
    }

    private static void RequireLinuxHost(PrototypeLinuxRtlCandidateProfileV2 profile)
    {
        if (!OperatingSystem.IsLinux() || GetEffectiveUserId() != 0)
            throw Refuse("CandidateOnly isolation requires the explicitly pinned root-owned Linux host");
        VerifyPinnedExecutable(profile.LauncherPath, profile.LauncherSha256);
        VerifyPinnedExecutable(profile.BubblewrapPath, profile.BubblewrapSha256);
        VerifyPinnedExecutable(Path.Combine(profile.ToolchainDirectory, "bin", "firtool"), profile.EmitterSha256);
        LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(profile.ToolchainDirectory);
        VerifyTrustedToolchainTree(profile.ToolchainDirectory);
        if (!File.Exists(profile.PackageArchivePath) || new FileInfo(profile.PackageArchivePath).Length is < 1 or > 536_870_912)
            throw Refuse("pinned toolchain package archive is missing or outside its bound");
        using (FileStream archive = new(profile.PackageArchivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            if (Convert.ToHexStringLower(SHA256.HashData(archive)) != profile.PackageArchiveSha256)
                throw Refuse("toolchain package archive differs from its external SHA pin");
        LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(profile.CgroupParent[..profile.CgroupParent.LastIndexOf('/')]);
        RequireNoSymlinkChain(profile.CandidateOutputRoot);
        if (!Directory.Exists(profile.CandidateOutputRoot))
            throw Refuse("candidate output root is missing");
    }

    private static void ValidateRequest(PrototypeLinuxRtlCandidateProfileV2 profile,
        PrototypeLinuxRtlCandidateRequestV2 request)
    {
        if (request.RequestedMode != Mode || string.IsNullOrWhiteSpace(request.RunId) ||
            !IsSha(request.RequestSha256) || !IsSha(request.SourceSha256) ||
            !IsSha(request.SelectedSymbolSha256) || request.MlirBytes is null ||
            request.MlirBytes.LongLength is < 1 || request.MlirBytes.LongLength > profile.MaximumInputBytes ||
            !IsWithin(request.CandidateOutputDirectory, profile.CandidateOutputRoot) ||
            Directory.Exists(request.CandidateOutputDirectory) || File.Exists(request.CandidateOutputDirectory))
            throw Refuse("request mode, pins, bounds, or output path are invalid");
        if (profile.MaximumInputBytes < request.MlirBytes.LongLength)
            throw Refuse("MLIR input exceeds the profile limit");
    }

    private static PinnedProcessToolBridge BuildPinnedBridge(PrototypeLinuxRtlCandidateProfileV2 profile) =>
        new([new PinnedTool("cw-linux-dash-launcher-v2", profile.LauncherPath, profile.LauncherSha256)],
            new ToolBridgeSecurityOptions
            {
                MaxConcurrentProcesses = 1,
                MaximumTimeout = TimeSpan.FromMilliseconds(profile.WallMilliseconds + 5_000),
                AllowedEnvironmentKeys = ["LANG", "LC_ALL"],
                ProtectedArtifactRoots = []
            });

    private static ToolInvocation BuildLauncherInvocation(PrototypeLinuxRtlCandidateProfileV2 profile,
        string cgroupPath, string inputPath, string outputMount)
    {
        var args = new List<string> { "-c", LauncherScript, "--", cgroupPath, profile.BubblewrapPath };
        args.AddRange([
            "--die-with-parent", "--new-session", "--unshare-all", "--unshare-net",
            "--clearenv", "--setenv", "HOME", "/tmp", "--setenv", "LANG", "C",
            "--setenv", "LC_ALL", "C",
            "--ro-bind", "/usr", "/usr", "--symlink", "usr/bin", "/bin",
            "--symlink", "usr/lib", "/lib", "--symlink", "usr/lib64", "/lib64",
            "--dir", "/input", "--ro-bind", inputPath, "/input/design.mlir",
            "--ro-bind", profile.ToolchainDirectory, "/toolchain",
            "--dir", "/output", "--bind", outputMount, "/output",
            "--tmpfs", "/tmp", "--size", "67108864",
            "--proc", "/proc", "--dev", "/dev", "--chdir", "/output", "--",
            "/toolchain/bin/firtool", "/input/design.mlir", "--verilog", "-o", "/output/candidate.sv"
        ]);
        return new ToolInvocation("cw-linux-dash-launcher-v2", args, profile.ToolchainDirectory,
            TimeSpan.FromMilliseconds(profile.WallMilliseconds + 1_000), MaxCapturedCharacters: 8192,
            Environment: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["LANG"] = "C", ["LC_ALL"] = "C"
            });
    }

    private static (string Path, bool ParentCreated) CreateCgroup(PrototypeLinuxRtlCandidateProfileV2 profile)
    {
        string parent = profile.CgroupParent;
        string controllerParent = parent[..parent.LastIndexOf('/')];
        LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(controllerParent);
        string subtree = File.ReadAllText(Path.Combine(controllerParent, "cgroup.subtree_control"));
        foreach (string controller in new[] { "cpu", "memory", "pids" })
            if (!subtree.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(controller, StringComparer.Ordinal))
                throw Refuse("parent cgroup does not delegate required controllers");

        bool parentCreated = !Directory.Exists(parent);
        string? child = null;
        try
        {
            if (parentCreated)
            {
                Directory.CreateDirectory(parent);
        RequireNoSymlinkChain(parent);
                File.WriteAllText(Path.Combine(parent, "cgroup.subtree_control"), "+cpu +memory +pids", Encoding.ASCII);
            }
            else
                LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(parent);

            string parentControllers = File.ReadAllText(Path.Combine(parent, "cgroup.controllers"));
            string parentSubtree = File.ReadAllText(Path.Combine(parent, "cgroup.subtree_control"));
            foreach (string controller in new[] { "cpu", "memory", "pids" })
                if (!parentControllers.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(controller, StringComparer.Ordinal) ||
                    !parentSubtree.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(controller, StringComparer.Ordinal))
                    throw Refuse("candidate cgroup parent lacks a delegated controller");

            child = Path.Combine(parent, "job-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(child);
            File.WriteAllText(Path.Combine(child, "cpu.max"), $"{profile.CpuQuotaMicros} {profile.CpuPeriodMicros}", Encoding.ASCII);
            File.WriteAllText(Path.Combine(child, "memory.max"), profile.MemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), Encoding.ASCII);
            File.WriteAllText(Path.Combine(child, "memory.swap.max"), "0", Encoding.ASCII);
            File.WriteAllText(Path.Combine(child, "pids.max"), profile.MaximumProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture), Encoding.ASCII);
            if (ReadCgroup(child, "cpu.max") != $"{profile.CpuQuotaMicros} {profile.CpuPeriodMicros}" ||
                ReadCgroup(child, "memory.max") != profile.MemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                ReadCgroup(child, "memory.swap.max") != "0" ||
                ReadCgroup(child, "pids.max") != profile.MaximumProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw Refuse("cgroup limits did not read back exactly");
            return (child, parentCreated);
        }
        catch
        {
            if (child is not null && Directory.Exists(child) && IsEmpty(child)) _ = Rmdir(child);
            if (parentCreated && Directory.Exists(parent) && IsEmpty(parent) && Directory.GetDirectories(parent).Length == 0)
                _ = Rmdir(parent);
            throw;
        }
    }

    private static void MountBoundedOutput(PrototypeLinuxRtlCandidateProfileV2 profile, string outputPath)
    {
        string options = $"size={profile.MaximumOutputBytes},nr_inodes={profile.MaximumOutputInodes},mode=0700";
        if (Mount("tmpfs", outputPath, "tmpfs", MsNosuid | MsNodev | MsNoexec, options) != 0)
            throw new IOException("CW-RTL-CANDIDATE-V2-001: bounded output tmpfs mount failed", new Win32Exception(Marshal.GetLastWin32Error()));
    }

    private static void UnmountBoundedOutput(string path)
    {
        if (Umount2(path, MntDetach) != 0)
            throw new IOException("CW-RTL-CANDIDATE-V2-001: bounded output tmpfs unmount failed", new Win32Exception(Marshal.GetLastWin32Error()));
    }

    private static void KillCgroup(string path)
    {
        string kill = Path.Combine(path, "cgroup.kill");
        if (File.Exists(kill)) File.WriteAllText(kill, "1", Encoding.ASCII);
    }

    private static bool IsEmpty(string path)
    {
        string events = Path.Combine(path, "cgroup.events");
        if (!File.Exists(events)) return true;
        return File.ReadAllLines(events).Any(line => line == "populated 0");
    }

    private static void WaitForEmpty(string path, TimeSpan maximumWait)
    {
        Stopwatch timer = Stopwatch.StartNew();
        while (!IsEmpty(path) && timer.Elapsed < maximumWait)
            Thread.Sleep(25);
        if (!IsEmpty(path)) throw Refuse("cgroup processes did not exit after cgroup.kill");
    }

    private static void RemoveCgroup(string child, bool parentCreated, string parent)
    {
        if (!IsEmpty(child)) throw Refuse("refusing to remove a populated candidate cgroup");
        if (Rmdir(child) != 0) throw new IOException("CW-RTL-CANDIDATE-V2-001: candidate cgroup cleanup failed", new Win32Exception(Marshal.GetLastWin32Error()));
        if (parentCreated && IsEmpty(parent) && Directory.GetDirectories(parent).Length == 0 &&
            Rmdir(parent) != 0)
            throw new IOException("CW-RTL-CANDIDATE-V2-001: candidate cgroup parent cleanup failed", new Win32Exception(Marshal.GetLastWin32Error()));
    }

    private static string ReadCgroup(string path, string name) =>
        File.ReadAllText(Path.Combine(path, name), Encoding.ASCII).Trim();

    private static void PublishCandidateOutput(PrototypeLinuxRtlCandidateProfileV2 profile,
        PrototypeLinuxRtlCandidateRequestV2 request, byte[] output, PrototypeLinuxRtlCandidateReceiptV2 receipt)
    {
        string parent = Path.GetDirectoryName(request.CandidateOutputDirectory)!;
        Directory.CreateDirectory(parent);
        RequireNoSymlinkChain(parent);
        string staging = Path.Combine(parent, ".candidate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            File.WriteAllBytes(Path.Combine(staging, "candidate.sv"), output);
            byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(receipt,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllBytes(Path.Combine(staging, "toolbridge-candidate-receipt.json"), receiptBytes);
            if (Directory.Exists(request.CandidateOutputDirectory) || File.Exists(request.CandidateOutputDirectory))
                throw Refuse("candidate output target appeared before atomic move");
            Directory.Move(staging, request.CandidateOutputDirectory);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            throw;
        }
    }

    private static void RequireRootOwnedDirectory(string path, bool allowCreate)
    {
        if (!Directory.Exists(path) && allowCreate) Directory.CreateDirectory(path);
        if (!Directory.Exists(path)) throw Refuse("temporary host root is unavailable");
        LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(path);
    }

    private static void RequireNoSymlinkChain(string path)
    {
        if (!Directory.Exists(path)) throw Refuse("expected candidate directory is missing");
        string? cursor = Path.GetFullPath(path);
        while (cursor is not null)
        {
            DirectoryInfo info = new(cursor);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("candidate output path contains a symbolic link");
            cursor = Directory.GetParent(cursor)?.FullName;
        }
    }

    private static void VerifyPinnedExecutable(string path, string expectedSha)
    {
        LinuxTrustedExecutablePolicy.RequireTrustedExecutable(path);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        string actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        if (!string.Equals(actual, expectedSha, StringComparison.Ordinal))
            throw Refuse("host executable differs from its profile pin");
    }

    private static void VerifyTrustedToolchainTree(string toolchainDirectory)
    {
        var pending = new Stack<string>();
        pending.Push(toolchainDirectory);
        while (pending.TryPop(out string? directory))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                bool directoryEntry = (attributes & FileAttributes.Directory) != 0;
                bool link = (attributes & FileAttributes.ReparsePoint) != 0;
                if (link)
                {
                    FileSystemInfo info = directoryEntry ? new DirectoryInfo(entry) : new FileInfo(entry);
                    FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true);
                    if (target is null || (!IsWithin(target.FullName, toolchainDirectory) &&
                        !IsWithin(target.FullName, "/usr")))
                        throw Refuse("toolchain contains a symbolic link outside pinned read-only roots");
                    LinuxTrustedExecutablePolicy.RequireTrustedExecutable(entry);
                    if (directoryEntry && IsWithin(target.FullName, toolchainDirectory))
                        pending.Push(target.FullName);
                    continue;
                }

                UnixFileMode mode = File.GetUnixFileMode(entry);
                if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                    throw Refuse("toolchain tree contains a group/other-writable path");
                if (directoryEntry)
                {
                    LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory(entry);
                    pending.Push(entry);
                }
                else
                    LinuxTrustedExecutablePolicy.RequireTrustedExecutable(entry);
            }
        }
    }

    private static bool IsWithin(string child, string parent)
    {
        if (string.IsNullOrWhiteSpace(child) || !Path.IsPathFullyQualified(child) ||
            Path.GetFullPath(child) != child || child.Contains('\0')) return false;
        string canonicalParent = Path.GetFullPath(parent).TrimEnd('/') + "/";
        return child.StartsWith(canonicalParent, StringComparison.Ordinal) &&
            !child.Contains("/../", StringComparison.Ordinal) && !child.EndsWith("/..", StringComparison.Ordinal);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit) && value == value.ToLowerInvariant();
    private static InvalidOperationException Refuse(string reason) => new("CW-RTL-CANDIDATE-V2-001: " + reason);
}
