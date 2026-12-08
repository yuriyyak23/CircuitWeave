using System.Collections.Immutable;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Creates the fixed bubblewrap command recipe for the proposed RTL profile. This is
/// inert data: callers must not execute it until a reviewed cgroup supervisor binds the
/// process tree before exec, enforces limits, and produces an independently pinned receipt.
/// </summary>
public sealed record LinuxRtlEmitterCommandRecipeV1(
    ImmutableArray<string> BubblewrapArguments,
    string EmitterPathInContainer,
    ImmutableArray<string> EmitterArguments,
    TimeSpan WallTimeout,
    long CpuMillis,
    long MemoryBytes,
    int MaximumProcesses,
    long MaximumInputBytes,
    long MaximumOutputBytes)
{
    public static LinuxRtlEmitterCommandRecipeV1 Create(LinuxRtlEmitterProfileV1 profile,
        string hostToolchainDirectory, string hostInputFile, string privateOutputDirectory)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // The only currently readable profile is Proposed. Making a recipe does not
        // promote it, but reject malformed/manual records as well as future drift.
        if (profile.FirtoolSha256 != "bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2" ||
            profile.BubblewrapSha256 != "d3a6c1b6b0e0474eaed6dbd055c0d601fd875af153976a0dc4aae75f4ea10868" ||
            profile.CpuMillis != 30_000 || profile.MemoryBytes != 1_073_741_824 ||
            profile.Pids != 32 || profile.WallMillis != 120_000 ||
            profile.MaxInputBytes != 4_194_304 || profile.MaxOutputBytes != 16_777_216 ||
            profile.InputMount != "ro:request-design.mlir:/input/design.mlir" ||
            profile.OutputMount != "rw:private-staging:/output" ||
            profile.OutputRelativePath != "candidate.sv")
            throw Refuse("profile is not the fixed v1 recipe");

        string toolchain = HostDirectory(hostToolchainDirectory);
        string input = HostFile(hostInputFile);
        string output = HostDirectory(privateOutputDirectory);
        if (new FileInfo(input).Length > profile.MaxInputBytes)
            throw Refuse("input exceeds fixed byte limit");
        // Keep this fixed-purpose. No caller-supplied bwrap flags, container paths,
        // environment, working directory, output filename, or emitter options.
        ImmutableArray<string> bwrap = ImmutableArray.Create(
            "--die-with-parent", "--new-session", "--unshare-all", "--unshare-net",
            "--clearenv", "--setenv", "HOME", "/tmp", "--setenv", "LANG", "C",
            "--ro-bind", "/usr", "/usr",
            "--ro-bind", toolchain, "/toolchain",
            "--ro-bind", input, "/input/design.mlir",
            "--bind", output, "/output",
            "--tmpfs", "/tmp", "--size", "67108864",
            "--proc", "/proc", "--dev", "/dev",
            "--chdir", "/output", "--",
            "/toolchain/bin/firtool");
        return new(bwrap, "/toolchain/bin/firtool",
            ["/input/design.mlir", "--verilog", "-o", "/output/candidate.sv"],
            TimeSpan.FromMilliseconds(profile.WallMillis), profile.CpuMillis,
            profile.MemoryBytes, profile.Pids, profile.MaxInputBytes, profile.MaxOutputBytes);
    }

    private static string HostDirectory(string path)
    {
        string canonical = Canonical(path);
        if (!Directory.Exists(canonical)) throw Refuse("required host directory missing");
        RejectLinks(canonical);
        return canonical;
    }

    private static string HostFile(string path)
    {
        string canonical = Canonical(path);
        if (!File.Exists(canonical)) throw Refuse("required host input missing");
        RejectLinks(canonical);
        if ((File.GetAttributes(canonical) & FileAttributes.Directory) != 0)
            throw Refuse("input is not a regular file");
        return canonical;
    }

    private static string Canonical(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw Refuse("host path must be absolute");
        string canonical = Path.GetFullPath(path);
        if (!string.Equals(canonical, path, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw Refuse("host path must be canonical");
        return canonical;
    }

    private static void RejectLinks(string path)
    {
        string cursor = path;
        while (true)
        {
            FileSystemInfo info = Directory.Exists(cursor) ? new DirectoryInfo(cursor) : new FileInfo(cursor);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("symlink/reparse path is forbidden");
            string? parent = Directory.GetParent(cursor)?.FullName;
            if (parent is null) return;
            cursor = parent;
        }
    }

    private static InvalidOperationException Refuse(string reason) =>
        new("CW-RTL-RECIPE-001: " + reason);
}
