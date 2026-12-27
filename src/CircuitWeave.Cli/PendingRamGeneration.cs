namespace CircuitWeave.Cli;

/// <summary>Owns only the new generation until the stable pointer has been replaced.</summary>
internal sealed class PendingRamGeneration : IDisposable
{
    private DirectoryInfo? pending;
    private FileStream? ownership;

    public string Create(string workspace, Guid invocation)
    {
        if (pending is not null || invocation == Guid.Empty)
            throw new InvalidOperationException("Invalid RAM generation lifetime.");
        DirectoryInfo root = new DirectoryInfo(Path.GetFullPath(workspace));
        for (DirectoryInfo? parent = root; parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked RAM workspace.");
        string path = Path.Combine(root.FullName, $"ram-set-{invocation:N}");
        string leasePath = path + ".owner";
        FileStreamOptions options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        FileStream lease = new FileStream(leasePath, options);
        ownership = lease;
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                throw new IOException("RAM generation already exists.");
            DirectoryInfo created = Directory.CreateDirectory(path);
            if (created.Attributes.HasFlag(FileAttributes.ReparsePoint) || created.Parent?.FullName != root.FullName.TrimEnd(Path.DirectorySeparatorChar) &&
                created.Parent?.FullName != root.FullName)
                throw new InvalidDataException("Invalid RAM generation directory.");
            pending = created;
            return created.FullName;
        }
        catch
        {
            ReleaseOwnership();
            throw;
        }
    }

    public void Complete()
    {
        pending = null;
        ReleaseOwnership();
    }

    private void ReleaseOwnership()
    {
        if (ownership is not { } lease) return;
        ownership = null;
        try { lease.Dispose(); }
        catch (IOException) { }
    }

    public void Dispose()
    {
        if (pending is null)
        {
            ReleaseOwnership();
            return;
        }
        pending = null;
        // A path can be replaced after validation. Retain the generation and
        // marker for exclusive recovery instead of recursively deleting it.
        ReleaseOwnership();
    }
}
