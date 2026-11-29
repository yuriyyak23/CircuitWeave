using System.Runtime.InteropServices;

namespace CircuitWeave.ToolBridge;

/// <summary>
/// Linux-only fail-closed policy for path-based Process.Start: every executable path component
/// must resolve through root-owned non-group/other-writable directories. Trusted root-owned
/// system symlinks are revalidated recursively; final regular file must not be setuid/setgid. Root / privileged mount changes are outside this threat model.
/// This does NOT provide atomic exec-by-fd and is NOT a hostile-binary sandbox.
/// </summary>
internal static class LinuxTrustedExecutablePolicy
{
    private const int AtFdcwd = -100;
    private const int AtSymlinkNoFollow = 0x100;
    private const uint BasicStats = 0x7ff;
    private const int FileTypeMask = 0xF000;
    private const int DirectoryType = 0x4000;
    private const int RegularType = 0x8000;
    private const int SymlinkType = 0xA000;
    private const int GroupOrOtherWrite = 0x12; // 0022 (octal)
    private const int SetUidOrSetGid = 0xC00; // 06000 (octal)

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct StatxInfo
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(20)] public uint UserId;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Statx(int dirfd, string path, int flags, uint mask, out StatxInfo info);

    public static string NormalizeAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.Contains('\0'))
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "An absolute canonical path is required.");
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Invalid path syntax.");
        }
        if (!string.Equals(path, full, StringComparison.Ordinal))
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                "Noncanonical path spelling is forbidden.");
        return full;
    }

    public static void RequireTrustedExecutable(string path)
    {
        RequireLinux();
        VerifyComponents(path, executable: true, depth: 0);
    }

    public static void RequireNonSymlinkDirectory(string directory)
    {
        RequireLinux();
        VerifyComponents(directory, executable: false, depth: 0);
    }

    private static void RequireLinux()
    {
        if (!OperatingSystem.IsLinux())
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UnsupportedHost,
                "Strict root-owned executable policy is implemented only on Linux.");
    }

    private static void VerifyComponents(string path, bool executable, int depth)
    {
        if (depth > 16)
            throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                "Executable link chain is too deep.");
        string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string current = "/";
        for (int i = 0; i <= parts.Length; i++)
        {
            if (i != 0) current = Path.Join(current, parts[i - 1]);
            bool final = i == parts.Length;
            StatxInfo info;
            try
            {
                if (Statx(AtFdcwd, current, AtSymlinkNoFollow, BasicStats, out info) != 0)
                    throw new ToolBridgeRefusalException(
                        executable ? ToolBridgeDiagnosticCodes.MissingExecutable :
                                     ToolBridgeDiagnosticCodes.InvalidInvocation,
                        "Path component is missing or inaccessible: " + current);
            }
            catch (EntryPointNotFoundException)
            {
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UnsupportedHost,
                    "Linux statx unavailable; cannot qualify executable path.");
            }
            catch (DllNotFoundException)
            {
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UnsupportedHost,
                    "Linux statx unavailable; cannot qualify executable path.");
            }

            int kind = info.Mode & FileTypeMask;
            if (kind == SymlinkType)
            {
                // Trusted, root-owned symlinks within already-qualified root-owned parent
                // directories are immutable to unprivileged workspace attackers. Modern
                // Linux distributions use such links for /usr/bin/printf -> coreutils.
                // Resolve and revalidate the ENTIRE target path, including its suffix.
                if (!executable || info.UserId != 0)
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Untrusted or working-directory symlink refused.");
                FileSystemInfo? target;
                try { target = File.ResolveLinkTarget(current, returnFinalTarget: false); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Executable symlink target cannot be resolved.");
                }
                if (target is null)
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Executable symlink target is absent.");
                string suffix = string.Join("/", parts.Skip(i));
                string resolved = Path.GetFullPath(target.FullName);
                if (suffix.Length != 0) resolved = Path.GetFullPath(Path.Join(resolved, suffix));
                VerifyComponents(resolved, executable: true, depth: depth + 1);
                return;
            }
            if (executable)
            {
                if (info.UserId != 0 || (info.Mode & GroupOrOtherWrite) != 0)
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Executable path chain must be root-owned and not group/other writable.");
                if (final ? kind != RegularType : kind != DirectoryType)
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Executable path has an unexpected file type.");
                if (final && (info.Mode & SetUidOrSetGid) != 0)
                    throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.UntrustedExecutable,
                        "Setuid/setgid executables are not eligible as compiler tools.");
            }
            else if (kind != DirectoryType)
                throw new ToolBridgeRefusalException(ToolBridgeDiagnosticCodes.InvalidInvocation,
                    "Working directory contains a non-directory component.");
        }
    }

    public static bool IsWithin(string path, string root) =>
        string.Equals(path, root, StringComparison.Ordinal) ||
        path.StartsWith(root.EndsWith('/') ? root : root + "/", StringComparison.Ordinal);
}
