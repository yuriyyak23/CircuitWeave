using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Cli;

/// <summary>Read-only working-tree identity: HEAD is context, not a clean-worktree assertion.</summary>
internal sealed record CapturedWordContext(string BaseCommit, string SourceSha256, string SourcePath, string CaptureSha256)
{
    internal static CapturedWordContext Create(string gitRoot, string sourcePath, string capturePath)
    {
        if (!Path.IsPathFullyQualified(gitRoot) || !Path.IsPathFullyQualified(sourcePath) || !Path.IsPathFullyQualified(capturePath))
            throw new InvalidDataException("Captured source, repository and capture paths must be absolute.");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gitRoot));
        string expectedSource = Path.GetFullPath(Path.Combine(root, GoldenAddWordCandidateCompiler.GoldenPath.Replace('/', Path.DirectorySeparatorChar)));
        string actualSource = Path.GetFullPath(sourcePath);
        if (!string.Equals(expectedSource, actualSource, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Working source is not the selected repository path.");
        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Git(root, "rev-parse", "--show-toplevel")));
        string remote = Git(root, "remote", "get-url", "origin").TrimEnd('/');
        if (!string.Equals(root, top, StringComparison.OrdinalIgnoreCase) ||
            remote is not ("https://github.com/yuriyyak23/HybridCPU-v2" or "https://github.com/yuriyyak23/HybridCPU-v2.git"))
            throw new InvalidDataException("Unexpected repository root or origin.");
        string head = Git(root, "rev-parse", "--verify", "HEAD");
        if (head.Length != 40 || head.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Invalid repository HEAD.");
        FileInfo captureInfo = new FileInfo(capturePath);
        if (!captureInfo.Exists || captureInfo.Length is < 1 or > 32 * 1024 * 1024 || (captureInfo.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Source capture missing, linked or oversized.");
        byte[] captureBytes = File.ReadAllBytes(capturePath);
        ReadOnlyMemory<byte> json = captureBytes;
        if (captureBytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) json = json[3..];
        using JsonDocument capture = JsonDocument.Parse(json);
        if (capture.RootElement.GetProperty("schema").GetString() != "circuitweave.msbuild-source-byte-inventory.v1")
            throw new InvalidDataException("Unsupported source capture.");
        JsonElement[] matches = capture.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            string.Equals(Path.GetFullPath(f.GetProperty("path").GetString()!), actualSource, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1 || matches[0].GetProperty("status").GetString() != "captured")
            throw new InvalidDataException("Working source not uniquely captured in MSBuild Compile items.");
        string expected = matches[0].GetProperty("sha256").GetString()!;
        CapturedWordContext context = new CapturedWordContext(head, expected, actualSource,
            Convert.ToHexString(SHA256.HashData(captureBytes)).ToLowerInvariant());
        context.Recheck(root);
        return context;
    }
    internal void Recheck(string root)
    {
        if (Git(root, "rev-parse", "--verify", "HEAD") != BaseCommit)
            throw new InvalidDataException("Repository HEAD changed during publication.");
        FileInfo info = new FileInfo(SourcePath);
        if (!info.Exists || info.Length is < 1 or > 2 * 1024 * 1024 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Working source missing, linked or oversized.");
        using FileStream file = new FileStream(SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant() != SourceSha256)
            throw new InvalidDataException("Working source bytes differ from capture.");
    }
    private static string Git(string root, params string[] args)
    {
        ProcessStartInfo start = new ProcessStartInfo("git") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.ArgumentList.Add("-C"); start.ArgumentList.Add(root);
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using Process process = Process.Start(start) ?? throw new InvalidDataException("Cannot start Git.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(10_000)) { process.Kill(entireProcessTree: true); throw new InvalidDataException("Git identity query timed out."); }
        string output = stdout.GetAwaiter().GetResult().Trim();
        _ = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0 || output.Length is < 1 or > 4096 || output.Contains('\n') || output.Contains('\r'))
            throw new InvalidDataException("Git identity query failed.");
        return output;
    }
}
