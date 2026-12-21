using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Visualization.Publishing;

internal static class WindowsPublicationIdentity
{
    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private const uint OpenReparsePoint = 0x00200000;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileId { public ulong Volume, Low, High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle ReOpenFile(SafeFileHandle source, uint access, FileShare share, uint flags);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle Open(string path, uint access, FileShare share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfo info);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, out FileId id, uint size);

    // Reopen the same object before dropping write access. A writer would
    // prevent ordinary FileShare.Read manifest readers from opening the result.
    internal static FileStream Observe(FileStream writer)
    {
        var handle = ReOpenFile(writer.SafeFileHandle, GenericRead, FileShare.ReadWrite | FileShare.Delete, 0);
        try
        {
            if (handle.IsInvalid) throw new IOException("Cannot retain the publication proposal.",
                new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
            return new FileStream(handle, FileAccess.Read);
        }
        catch { handle.Dispose(); throw; }
    }

    // Hold the installed file against writes, deletion and rename throughout
    // the manifest and snapshot verification performed by the caller.
    internal static SafeFileHandle HoldInstalled(FileStream proposal, string pointer, int length)
    {
        var installed = Open(pointer, GenericRead, FileShare.Read, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        try
        {
            if (installed.IsInvalid)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error is 32 or 33) throw new IOException("Publication pointer is busy.");
                throw new InvalidDataException($"Cannot open installed publication pointer ({error}).");
            }
            FileId source = Identity(proposal.SafeFileHandle, length);
            FileId target = Identity(installed, length);
            if (source.Volume != target.Volume || source.Low != target.Low || source.High != target.High)
                throw new InvalidDataException("Installed pointer differs from the original publication attempt.");
            return installed;
        }
        catch { installed.Dispose(); throw; }
    }

    internal static SafeFileHandle OpenDirectory(string path, SafeFileHandle? proposal)
    {
        const uint listDirectory = 0x01, readAttributes = 0x80, backupSemantics = 0x02000000;
        FileShare share = proposal is null ? FileShare.ReadWrite | FileShare.Delete : FileShare.ReadWrite;
        // Attribute-only opens do not participate in normal share checks.
        uint access = proposal is null ? readAttributes : readAttributes | listDirectory;
        var handle = Open(path, access, share, IntPtr.Zero, OpenExisting,
            backupSemantics | OpenReparsePoint, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error is 32 or 33) throw new IOException("Publication directory is busy.");
                throw new InvalidDataException($"Cannot open publication directory ({error}).");
            }
            FileId target = Identity(handle, null);
            if (proposal is not null)
            {
                FileId source = Identity(proposal, null);
                if (source.Volume != target.Volume || source.Low != target.Low || source.High != target.High)
                    throw new InvalidDataException("Installed directory differs from the original publication attempt.");
            }
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref byte value, uint size);

    // Delete through the checked handle, without resolving the name a second time.
    internal static void TryDeleteProposal(FileStream proposal, string path, int length)
    {
        const uint deleteAccess = 0x00010000;
        const int fileDispositionInfo = 4;
        using var target = Open(path, GenericRead | deleteAccess, FileShare.Read, IntPtr.Zero,
            OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (target.IsInvalid) return;
        FileId source = Identity(proposal.SafeFileHandle, length);
        FileId current = Identity(target, length);
        if (source.Volume != current.Volume || source.Low != current.Low || source.High != current.High) return;
        byte delete = 1;
        _ = SetFileInformationByHandle(target, fileDispositionInfo, ref delete, sizeof(byte));
    }

    private static FileId Identity(SafeFileHandle handle, int? length)
    {
        const int fileIdInfo = 18;
        if (!GetFileInformationByHandle(handle, out FileInfo info) ||
            (info.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ||
            ((info.Attributes & (uint)FileAttributes.Directory) != 0) != (length is null) ||
            length is int size && (info.Links != 1 || info.SizeHigh != 0 || info.SizeLow != size) ||
            !GetFileInformationByHandleEx(handle, fileIdInfo, out FileId id, (uint)Marshal.SizeOf<FileId>()) ||
            id.Low == 0 && id.High == 0)
            throw new InvalidDataException("Publication file identity is unavailable or invalid.");
        return id;
    }
}
