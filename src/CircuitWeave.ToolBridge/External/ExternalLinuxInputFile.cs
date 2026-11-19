using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Linux-only, descriptor-anchored preflight for a regular input file.
/// openat2 resolves the entire canonical workspace path without symlinks, then
/// resolves the relative input beneath that directory fd without symlinks,
/// magic links or mount crossings. No PATH-based stat/open race is needed.
/// This does NOT freeze bytes for later native execution, qualify the loader,
/// or provide a process/namespace sandbox: EXT01 launch remains denied.
/// </summary>
internal static class ExternalLinuxInputFile
{
    // Linux x86-64 and arm64 syscall number; unsupported architectures fail closed.
    private const long SysOpenat2 = 437;
    private const int AtFdcwd = -100;
    private const int AtEmptyPath = 0x1000;
    private const uint StatxBasicStats = 0x7ff;
    private const int TypeMask = 0xF000;
    private const int RegularFile = 0x8000;

    private const ulong ONonblock = 0x800;
    private const ulong ODirectory = 0x10000;
    private const ulong OCloexec = 0x80000;
    private const ulong OPath = 0x200000;
    private const ulong ResolveNoXdev = 0x01;
    private const ulong ResolveNoMagiclinks = 0x02;
    private const ulong ResolveNoSymlinks = 0x04;
    private const ulong ResolveBeneath = 0x08;

    // ENOSYS, EINVAL, EPERM: syscall absent, unsupported flags or seccomp denial.
    private const int Enosys = 38;
    private const int Einval = 22;
    private const int Eperm = 1;
    private const int Eloop = 40;
    private const int Exdev = 18;
    private const int Eagain = 11;

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenHow
    {
        public ulong Flags;
        public ulong Mode;
        public ulong Resolve;
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxStatx
    {
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
    }

    [DllImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static extern long Syscall(long number, int dirfd,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref OpenHow how, ulong size);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Statx(int dirfd, string pathname, int flags, uint mask,
        out LinuxStatx info);

    /// <summary>
    /// Open a file from the immutable approved relative spelling. The descriptor
    /// represents exactly the object checked by statx/hash even if the caller
    /// renames an ancestor during opening. Never fall back to File.Open on error.
    /// </summary>
    internal static FileStream OpenRegularRead(string workspaceRoot, string relativePath,
        long declaredSize)
    {
        if (!OperatingSystem.IsLinux() ||
            RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
            throw new ExternalToolRefusal("CW-EXT01-OS",
                "Linux openat2 is qualified only for x86-64 and arm64.");
        if (declaredSize is < 0 or > 64L * 1024 * 1024)
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input size out of bounds.");
        if (string.IsNullOrWhiteSpace(workspaceRoot) ||
            !Path.IsPathFullyQualified(workspaceRoot) ||
            !string.Equals(Path.GetFullPath(workspaceRoot), workspaceRoot, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 4096 ||
            relativePath[0] == '/' || relativePath.Contains('\\') ||
            relativePath.Contains('\0') ||
            relativePath.Split('/').Any(part => part is "" or "." or ".."))
            throw new ExternalToolRefusal("CW-EXT01-PATH", "Canonical relative workspace path required.");

        // openat2 with NO_SYMLINKS guards every parent component as the kernel
        // traverses it, including ancestors of the workspace root.
        using SafeFileHandle workspace = OpenPath(AtFdcwd, workspaceRoot,
            OPath | ODirectory | OCloexec,
            ResolveNoSymlinks | ResolveNoMagiclinks, "CW-EXT01-PATH");
        SafeFileHandle file = OpenPath(workspace.DangerousGetHandle().ToInt32(), relativePath,
            ONonblock | OCloexec,
            ResolveBeneath | ResolveNoSymlinks | ResolveNoMagiclinks | ResolveNoXdev,
            "CW-EXT01-INPUT");
        try
        {
            LinuxStatx stat;
            try
            {
                if (Statx(file.DangerousGetHandle().ToInt32(), "", AtEmptyPath,
                    StatxBasicStats, out stat) != 0)
                    throw new ExternalToolRefusal("CW-EXT01-INPUT",
                        "Input descriptor cannot be qualified by statx.");
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
            {
                throw new ExternalToolRefusal("CW-EXT01-OS",
                    "Required Linux statx unavailable.");
            }
            if ((stat.Mode & TypeMask) != RegularFile || stat.Size != (ulong)declaredSize)
                throw new ExternalToolRefusal("CW-EXT01-INPUT",
                    "Input descriptor is not a regular file of the declared size.");
            return new FileStream(file, FileAccess.Read, 65536, isAsync: true);
            // The FileStream owns the input fd after successful construction.
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static SafeFileHandle OpenPath(int dirfd, string path, ulong flags, ulong resolve,
        string denialCode)
    {
        OpenHow how = new OpenHow { Flags = flags, Mode = 0, Resolve = resolve };
        long fd;
        try
        {
            fd = Syscall(SysOpenat2, dirfd, path, ref how, (ulong)Marshal.SizeOf<OpenHow>());
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new ExternalToolRefusal("CW-EXT01-OS", "Linux openat2 syscall unavailable.");
        }
        if (fd < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error is Enosys or Einval or Eperm)
                throw new ExternalToolRefusal("CW-EXT01-OS",
                    "Linux openat2 is missing, blocked or incompatible; no fallback allowed.");
            if (error is Eloop or Exdev or Eagain)
                throw new ExternalToolRefusal("CW-EXT01-PATH",
                    "Symlink, mount boundary or path-resolution race refused.");
            throw new ExternalToolRefusal(denialCode,
                "Descriptor-anchored workspace path or regular input unavailable.");
        }
        return new SafeFileHandle(new IntPtr(fd), ownsHandle: true);
    }
}
