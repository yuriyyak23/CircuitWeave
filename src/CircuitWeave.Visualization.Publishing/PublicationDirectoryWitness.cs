using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>Retains the original directory through a single same-volume publication move.</summary>
public sealed class PublicationDirectoryWitness : IDisposable
{
    private readonly SafeFileHandle? _source;
    private string? _ownedPath;

    /// <summary>True only after the staging name was relinquished for the single rename.</summary>
    public bool MoveAttempted { get; private set; }

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode,
        ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateWindows(string path, IntPtr security);

    [DllImport("libc", EntryPoint = "mkdir", SetLastError = true)]
    private static extern int CreateUnix([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);

    /// <summary>Create one private staging directory. Never adopt an existing
    /// directory, even when it happens to be empty.</summary>
    public static PublicationDirectoryWitness CreateNew(string staging)
    {
        staging = Path.GetFullPath(staging);
        bool created = OperatingSystem.IsWindows()
            ? CreateWindows(staging, IntPtr.Zero)
            : CreateUnix(staging, 0x1c0) == 0; // 0700
        if (!created) throw new IOException("Cannot exclusively create publication staging.",
            new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError()));
        try
        {
            return new PublicationDirectoryWitness(staging) { _ownedPath = staging };
        }
        catch
        {
            // Creation succeeded but identity acquisition failed. Do not leave
            // an empty orphan marker behind; never recurse because this method
            // has not handed the directory to a writer yet.
            try { Directory.Delete(staging, recursive: false); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Recheck the source on platforms supporting recovery.</summary>
    public void RequireSource(string path)
    {
        if (_source is not null) HoldInstalled(path)?.Dispose();
    }

    /// <summary>Consume the staging name before rename. Even a lost acknowledgement
    /// must never allow a second move or a delete using that name.</summary>
    public void MoveTo(string destination, CancellationToken token = default)
    {
        string path = _ownedPath ?? throw new InvalidOperationException("No owned staging directory.");
        RequireSource(path);
        token.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _ownedPath, null, path) != path)
            throw new InvalidOperationException("Publication staging already consumed.");
        MoveAttempted = true;
        try
        {
            Directory.Move(path, destination);
        }
        catch
        {
            // Directory.Move can fail before the source is consumed (for
            // example when the destination already exists). Restore ownership
            // only after proving the original identity is still at its source;
            // an ambiguous rename remains consumed and is left to recovery.
            try
            {
                if (_source is null)
                    throw new InvalidDataException("Publication staging identity is unavailable.");
                RequireSource(path);
                if (Interlocked.CompareExchange(ref _ownedPath, path, null) is null)
                    MoveAttempted = false;
            }
            catch { }
            throw;
        }
    }

    /// <summary>Only clean up a still-owned staging directory before rename.
    /// The caller must serialize access to its private staging area.</summary>
    private void TryRemoveStaging()
    {
        if (Interlocked.Exchange(ref _ownedPath, null) is not { } path || _source is null) return;
        try
        {
            // Keep the destination handle alive through the delete. Disposing
            // the identity witness before Directory.Delete leaves a replacement
            // window on platforms that can hold the directory open.
            using IDisposable? held = HoldInstalled(path);
            if (OperatingSystem.IsLinux())
                return; // no conditional directory unlink primitive is available here
            // Never recursively delete a retained staging directory. A file or
            // subdirectory can appear after the identity check; recursive delete
            // would then remove content that this attempt did not create. Leave
            // a non-empty stage for the next lock holder's bounded cleanup.
            Directory.Delete(path, recursive: false);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
    }

    /// <summary>Open the staging directory before attempting the move.</summary>
    public PublicationDirectoryWitness(string staging)
    {
        if (OperatingSystem.IsWindows())
            _source = WindowsPublicationIdentity.OpenDirectory(staging, null);
        else if (OperatingSystem.IsLinux() &&
            RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64)
            _source = LinuxPublicationIdentity.OpenDirectory(staging);
    }

    /// <summary>Check the destination before and after independently validating the
    /// dataset. Dispose the optional Windows handle only after validation.</summary>
    public IDisposable? HoldInstalled(string destination)
    {
        if (_source is null) throw new InvalidDataException("Directory identity is unavailable.");
        ObjectDisposedException.ThrowIf(_source.IsClosed, this);
        if (OperatingSystem.IsWindows()) return WindowsPublicationIdentity.OpenDirectory(destination, _source);
        LinuxPublicationIdentity.RequireDirectory(_source, destination);
        return null;
    }

    /// <summary>Clean up an uncommitted private stage, then release the witness.</summary>
    public void Dispose()
    {
        try { TryRemoveStaging(); }
        finally { _source?.Dispose(); }
    }
}
