namespace CircuitWeave.Cli;

/// <summary>Owns only the new generation until the stable pointer has been replaced.</summary>
internal sealed class PendingRamGeneration : IDisposable
{
    private DirectoryInfo? pending;

    public string Create(string workspace, Guid invocation)
    {
        if (pending is not null || invocation == Guid.Empty)
            throw new InvalidOperationException("Invalid RAM generation lifetime.");
        DirectoryInfo root = new DirectoryInfo(Path.GetFullPath(workspace));
        for (DirectoryInfo? parent = root; parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked RAM workspace.");
        string path = Path.Combine(root.FullName, $"ram-set-{invocation:N}");
        if (Directory.Exists(path) || File.Exists(path))
            throw new IOException("RAM generation already exists.");
        DirectoryInfo created = Directory.CreateDirectory(path);
        if (created.Attributes.HasFlag(FileAttributes.ReparsePoint) || created.Parent?.FullName != root.FullName.TrimEnd(Path.DirectorySeparatorChar) &&
            created.Parent?.FullName != root.FullName)
            throw new InvalidDataException("Invalid RAM generation directory.");
        pending = created;
        return created.FullName;
    }

    public void Complete() => pending = null;

    public void Dispose()
    {
        if (pending is not { } directory) return;
        pending = null;
        try
        {
            for (DirectoryInfo? parent = directory; parent is not null; parent = parent.Parent)
            {
                parent.Refresh();
                if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
            }
            directory.Delete(recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
