using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>Bind post-rename recovery to the still-open original proposal.</summary>
internal static class LinuxPublicationIdentity
{
    private const int AtEmptyPath = 0x1000;
    private const int AtSymlinkNoFollow = 0x100;
    private const int AtCurrentDirectory = -100;
    private const uint Required = 0x001 | 0x004 | 0x100 | 0x200; // TYPE, NLINK, INO, SIZE

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Stat
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Links;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int ReadDescriptor(SafeFileHandle fd, string path, int flags, uint mask, out Stat stat);

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int ReadPath(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out Stat stat);

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern SafeFileHandle Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    internal static SafeFileHandle OpenDirectory(string path)
    {
        const int pathOnly = 0x200000, closeOnExec = 0x80000;
        // Linux arm64 uses the ARM O_DIRECTORY and O_NOFOLLOW values.
        int directoryNoFollow = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? 0x4000 | 0x8000 : 0x10000 | 0x20000;
        SafeFileHandle handle = Open(path, pathOnly | closeOnExec | directoryNoFollow);
        if (!handle.IsInvalid) return handle;
        int errno = Marshal.GetLastPInvokeError();
        handle.Dispose();
        throw new IOException($"Cannot retain publication directory (errno {errno}).");
    }

    internal static void RequireInstalled(FileStream proposal, string pointer, int length) =>
        RequireIdentity(proposal.SafeFileHandle, pointer, length);

    internal static void RequireDirectory(SafeFileHandle proposal, string path) =>
        RequireIdentity(proposal, path, null);

    private static void RequireIdentity(SafeFileHandle proposal, string pointer, int? length)
    {
        bool Valid(Stat value) => (value.Mask & Required) == Required && value.Inode != 0 &&
            (length is int size
                ? (value.Mode & 0xf000) == 0x8000 && value.Links == 1 && value.Size == (ulong)size
                : (value.Mode & 0xf000) == 0x4000 && value.Links > 0);
        try
        {
            if (ReadDescriptor(proposal, "", AtEmptyPath, Required, out Stat source) != 0 ||
                ReadPath(AtCurrentDirectory, pointer, AtSymlinkNoFollow, Required, out Stat installed) != 0)
            {
                int errno = Marshal.GetLastPInvokeError();
                if (errno is 4 or 11) // EINTR, EAGAIN: no identity was returned.
                    throw new IOException($"Publication identity read interrupted (errno {errno}).");
                throw new InvalidDataException($"Publication file identity unavailable (errno {errno}).");
            }
            if (!Valid(source) || !Valid(installed) || source.DeviceMajor != installed.DeviceMajor ||
                source.DeviceMinor != installed.DeviceMinor || source.Inode != installed.Inode)
                throw new InvalidDataException("Installed pointer does not identify the original publication attempt.");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new InvalidDataException("Publication file identity is unavailable.", ex);
        }
    }
}
