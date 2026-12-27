namespace CircuitWeave.Visualization.Publishing;

/// <summary>File identity checks shared by the snapshot and RAM set publishers.
/// These checks do not validate the contents or authorize a publication.</summary>
public static class PublicationFileIdentity
{
    /// <summary>Sharing required when creating a private proposal with write access.</summary>
    public static FileShare WriterShare => OperatingSystem.IsLinux() ? FileShare.Read | FileShare.Delete :
        OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    /// <summary>After flushing, retain the original file across rename. On Linux
    /// the returned stream is the writer. Elsewhere the writer is closed and the
    /// caller owns the returned reader, if the platform supports recovery.</summary>
    public static FileStream? RetainForMove(FileStream writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (OperatingSystem.IsLinux()) return writer;
        FileStream? reader = OperatingSystem.IsWindows() ? WindowsPublicationIdentity.Observe(writer) : null;
        try { writer.Dispose(); }
        catch { reader?.Dispose(); throw; }
        return reader;
    }

    /// <summary>Under the workspace commit lock, check the original file and
    /// its flushed contents immediately before the single rename.</summary>
    public static void RequireProposal(FileStream? witness, string path, ReadOnlySpan<byte> expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (witness is null) return; // Legacy platforms without rename recovery.
        using var held = HoldInstalled(witness, path, expected.Length);
        Span<byte> buffer = stackalloc byte[8192];
        int offset = 0;
        while (offset < expected.Length)
        {
            token.ThrowIfCancellationRequested();
            int read = RandomAccess.Read(witness.SafeFileHandle, buffer[..Math.Min(buffer.Length, expected.Length - offset)], offset);
            if (read == 0 || !buffer[..read].SequenceEqual(expected.Slice(offset, read)))
                throw new InvalidDataException("Publication proposal changed before installation.");
            offset += read;
        }
        HoldInstalled(witness, path, expected.Length)?.Dispose();
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Best-effort cleanup under the commit lock. A reused source name
    /// does not grant ownership. Call before releasing the proposal handles.</summary>
    public static void TryRemoveProposal(FileStream writer, FileStream? witness, string path)
    {
        try
        {
            using FileStream? partial = witness is null ? RetainForMove(writer) : null;
            FileStream? original = witness ?? partial;
            if (original is null || original.Length > int.MaxValue) return;
            int length = checked((int)original.Length);
            if (OperatingSystem.IsWindows())
                WindowsPublicationIdentity.TryDeleteProposal(original, path, length);
            else if (OperatingSystem.IsLinux())
            {
                // A path-based unlink is not conditional on Linux: the name can
                // be replaced after the inode check. Keep the marker for the
                // next bounded recovery pass rather than deleting another file.
                LinuxPublicationIdentity.RequireInstalled(original, path, length);
                return;
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ObjectDisposedException or OverflowException) { }
    }

    /// <summary>Require the same regular file at the destination. Hold the returned
    /// Windows handle through verification. Repeat the check after reading on all platforms.</summary>
    public static IDisposable? HoldInstalled(FileStream? proposal, string pointer, int length)
    {
        if (proposal is null)
            throw new InvalidDataException("Publication recovery requires the original file handle.");
        if (OperatingSystem.IsWindows())
            return WindowsPublicationIdentity.HoldInstalled(proposal, pointer, length);
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("Publication file identity is unavailable.");
        LinuxPublicationIdentity.RequireInstalled(proposal, pointer, length);
        return null;
    }
}
