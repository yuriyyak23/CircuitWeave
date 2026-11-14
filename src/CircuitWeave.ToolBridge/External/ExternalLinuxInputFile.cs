using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Linux-only preflight read of a REGULAR file, through a no-follow, nonblocking fd.
/// This guards against FIFO/device hangs and final-component symlink replacement
/// between a stat and open. It does NOT freeze workspace bytes for later execution:
/// no execution is permitted by EXT01. Parent-directory rename races remain out of scope.
/// </summary>
internal static class ExternalLinuxInputFile
{
    private const int OpenReadOnlyNonblockingNoFollowCloexec =
        0x800 | 0x20000 | 0x80000; // Linux O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC
    private const int AtEmptyPath = 0x1000;
    private const uint StatxBasicStats = 0x7ff;
    private const int TypeMask = 0xF000;
    private const int RegularFile = 0x8000;

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxStatx
    {
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Open(string pathname, int flags);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int Statx(int dirfd, string pathname, int flags, uint mask, out LinuxStatx info);

    internal static FileStream OpenRegularRead(string path, long declaredSize)
    {
        if (!OperatingSystem.IsLinux())
            throw new ExternalToolRefusal("CW-EXT01-OS", "Linux-only input security policy.");
        if (declaredSize is < 0 or > 64L * 1024 * 1024)
            throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input size out of bounds.");

        int fd;
        try { fd = Open(path, OpenReadOnlyNonblockingNoFollowCloexec); }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
        {
            throw new ExternalToolRefusal("CW-EXT01-OS", "Required Linux descriptor API unavailable.");
        }

        if (fd < 0)
            throw new ExternalToolRefusal("CW-EXT01-INPUT",
                "Input cannot be opened without following links, or is inaccessible.");

        // Own the descriptor immediately so statx/read errors cannot leak an fd.
        SafeFileHandle handle = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
        try
        {
            LinuxStatx stat;
            try
            {
                if (Statx(fd, "", AtEmptyPath, StatxBasicStats, out stat) != 0)
                    throw new ExternalToolRefusal("CW-EXT01-INPUT", "Input descriptor cannot be qualified.");
            }
            catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException)
            {
                throw new ExternalToolRefusal("CW-EXT01-OS", "Required Linux statx unavailable.");
            }
            if ((stat.Mode & TypeMask) != RegularFile || stat.Size != (ulong)declaredSize)
                throw new ExternalToolRefusal("CW-EXT01-INPUT",
                    "Input descriptor is not a regular file of the declared size.");
            FileStream stream = new FileStream(handle, FileAccess.Read, 65536, isAsync: true);
            // FileStream takes ownership of the handle. No further use of 'handle' after return.
            return stream;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }
}
