using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CircuitWeave.Cli;

/// <summary>Stages exact pinned clocked inputs in a private Linux workspace for host custody.</summary>
internal static class ClockedParityWorkspace
{
    [DllImport("libc", EntryPoint = "mkdir", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int MakeDirectory(string path, uint mode);

    internal static (string SourcePath, string NativePath, string CirctPath) Stage(
        string workspace, byte[] expectations, byte[] native, byte[] circt)
    {
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("FG14-CLOCKED-STAGE: Linux workspace required.");
        if (expectations is not { Length: > 0 and <= 16 * 1024 * 1024 } ||
            native is not { Length: > 0 and <= 8 * 1024 * 1024 } ||
            circt is not { Length: > 0 and <= 1024 * 1024 })
            throw new InvalidDataException("FG14-CLOCKED-STAGE: Input exceeds the staging bounds.");

        CheckDirectory(workspace);
        string directory = CreatePrivateDirectory(workspace);
        string sourcePath = Path.Combine(directory, "expectations.json");
        string nativePath = Path.Combine(directory, "native.sv");
        string circtPath = Path.Combine(directory, "circt.sv");
        List<string> created = [];
        try
        {
            WritePinned(sourcePath, expectations, created);
            WritePinned(nativePath, native, created);
            WritePinned(circtPath, circt, created);
            return (sourcePath, nativePath, circtPath);
        }
        catch
        {
            // Remove only files created by this invocation. Never traverse the workspace.
            CheckDirectory(directory);
            foreach (string path in created)
                File.Delete(path);
            Directory.Delete(directory, recursive: false);
            throw;
        }
    }

    private static void CheckDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            Path.GetFullPath(path) != path || !Directory.Exists(path))
            throw new InvalidDataException("FG14-CLOCKED-STAGE: Expected a canonical absolute directory.");
        for (DirectoryInfo? current = new(path); current is not null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0 || current.LinkTarget is not null)
                throw new InvalidDataException("FG14-CLOCKED-STAGE: Workspace contains a symbolic link.");
    }

    private static string CreatePrivateDirectory(string workspace)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            CheckDirectory(workspace);
            string directory = Path.Combine(workspace, "cw-clocked-pair-" + Guid.NewGuid().ToString("N"));
            if (MakeDirectory(directory, 0x1C0) == 0) // 0700
            {
                CheckDirectory(directory);
                return directory;
            }
            int error = Marshal.GetLastPInvokeError();
            if (error != 17)
                throw new IOException("FG14-CLOCKED-STAGE: Cannot create private directory, errno " + error + ".");
        }
        throw new IOException("FG14-CLOCKED-STAGE: Cannot allocate a unique private directory.");
    }

    private static void WritePinned(string path, byte[] bytes, List<string> created)
    {
        CheckDirectory(Path.GetDirectoryName(path)!);
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            created.Add(path);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("FG14-CLOCKED-STAGE: Staged input became a symbolic link.");
        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (read.Length != bytes.Length || Convert.ToHexStringLower(SHA256.HashData(read)) != digest)
            throw new IOException("FG14-CLOCKED-STAGE: Staged bytes differ.");
    }
}
