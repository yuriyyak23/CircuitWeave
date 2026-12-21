using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Verifies an externally pinned Windows .NET/Roslyn toolchain inventory and copies
/// only those exact bytes into a fresh caller-owned sandbox directory.
/// The resulting candidate receipt establishes neither toolchain provenance nor admission.
/// </summary>
public static class CscPinnedToolchainStagerV1
{
    public const string Schema = "circuitweave.windows-dotnet-csc-toolchain/v1";
    public const string ReceiptSchema = "circuitweave.windows-dotnet-csc-toolchain-staging-receipt/v1";
    public const int MaximumFiles = 4096;
    public const int MaximumManifestBytes = 4 * 1024 * 1024;
    public const long MaximumTotalBytes = 2L * 1024 * 1024 * 1024;

    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public sealed record ToolchainFile(
        string Group,
        string SourceRelativePath,
        string StageRelativePath,
        long Bytes,
        string Sha256);

    public sealed record Manifest(
        string Schema,
        string Status,
        string Sdk,
        string Runtime,
        string HostFxr,
        ImmutableArray<ToolchainFile> Files,
        long TotalBytes);

    public sealed record Request(
        ReadOnlyMemory<byte> ManifestBytes,
        string ExpectedManifestSha256,
        string SourceRoot,
        string SandboxRoot,
        string DestinationRoot);

    public sealed record StagedFile(
        string Group,
        string SourceRelativePath,
        string StageRelativePath,
        long Bytes,
        string Sha256);

    public sealed record Result(
        string Schema,
        string Status,
        string ManifestSha256,
        int FileCount,
        long TotalBytes,
        string SourcePinsVerified,
        string DestinationPinsVerified,
        string Provenance,
        string Admission,
        ImmutableArray<StagedFile> Files,
        ImmutableArray<string> Diagnostics);

    /// <summary>
    /// Verifies the complete source set before writing, then copies each file exclusively
    /// and rehashes the destination. The destination must be an empty ordinary directory
    /// strictly below the caller's sandbox root. No path supplied by the caller is removed.
    /// </summary>
    public static Result Stage(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? manifestSha = null;
        ImmutableArray<string>.Builder diagnostics = ImmutableArray.CreateBuilder<string>();
        ImmutableArray<StagedFile>.Builder staged = ImmutableArray.CreateBuilder<StagedFile>();
        long totalBytes = 0;
        bool sourcePinsVerified = false;
        bool destinationPinsVerified = false;

        try
        {
            if (request.ManifestBytes.Length is <= 0 or > MaximumManifestBytes)
                throw new InvalidDataException("Toolchain manifest is empty or exceeds its byte bound.");
            manifestSha = Hash(request.ManifestBytes.Span);
            if (!FixedHex(manifestSha, request.ExpectedManifestSha256))
                throw new InvalidDataException("Toolchain manifest SHA-256 differs from its external pin.");

            Manifest manifest = JsonSerializer.Deserialize<Manifest>(request.ManifestBytes.Span, StrictJson) ??
                throw new InvalidDataException("Toolchain manifest is empty.");
            ValidateManifest(manifest, out totalBytes);

            string sourceRoot = ValidateOrdinaryRoot(request.SourceRoot, "source");
            string sandboxRoot = ValidateOrdinaryRoot(request.SandboxRoot, "sandbox");
            string destinationRoot = ValidateOrdinaryRoot(request.DestinationRoot, "destination");
            if (!IsStrictlyUnder(destinationRoot, sandboxRoot))
                throw new InvalidDataException("Toolchain destination must be a strict descendant of the caller sandbox root.");
            if (IsUnderOrSame(destinationRoot, sourceRoot) || IsUnderOrSame(sourceRoot, destinationRoot))
                throw new InvalidDataException("Toolchain source and destination roots must be disjoint.");
            EnsureNoReparsePath(destinationRoot, sandboxRoot);
            EnsureNoReparsePoint(destinationRoot);
            if (Directory.EnumerateFileSystemEntries(destinationRoot).Any())
                throw new InvalidDataException("Toolchain destination must be fresh and empty.");

            List<(ToolchainFile File, string Source, string Destination)> planned = new List<(ToolchainFile File, string Source, string Destination)>();
            foreach (ToolchainFile file in manifest.Files)
            {
                string source = SafeUnder(sourceRoot, file.SourceRelativePath);
                string destination = SafeUnder(destinationRoot, file.StageRelativePath);
                EnsureNoReparsePath(source, sourceRoot);
                FileInfo info = new FileInfo(source);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new FileNotFoundException("Pinned toolchain source is missing or is a reparse point.", source);
                if (info.Length != file.Bytes || !FixedHex(HashFile(source), file.Sha256))
                    throw new InvalidDataException("Toolchain source bytes differ from their manifest pin: " + file.SourceRelativePath);
                planned.Add((file, source, destination));
            }
            sourcePinsVerified = true;

            foreach ((ToolchainFile file, string source, string destination) in planned)
            {
                string parent = Path.GetDirectoryName(destination) ??
                    throw new InvalidDataException("Staged toolchain file has no parent directory.");
                CreateDirectoriesUnder(destinationRoot, parent);
                EnsureNoReparsePath(parent, destinationRoot);
                using (FileStream input = new(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (FileStream output = new(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                FileInfo stagedInfo = new(destination);
                if (!stagedInfo.Exists || stagedInfo.Length != file.Bytes || !FixedHex(HashFile(destination), file.Sha256))
                    throw new InvalidDataException("Staged toolchain bytes failed post-copy verification: " + file.StageRelativePath);
                staged.Add(new(file.Group, file.SourceRelativePath, file.StageRelativePath,
                    file.Bytes, file.Sha256.ToLowerInvariant()));
            }
            destinationPinsVerified = staged.Count == manifest.Files.Length;
            if (!destinationPinsVerified)
                throw new InvalidDataException("Staged toolchain file count differs from the pinned manifest.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or JsonException or FormatException or OverflowException or NotSupportedException)
        {
            diagnostics.Add(ex.GetType().Name + ":" + ex.Message);
        }

        bool passed = diagnostics.Count == 0 && sourcePinsVerified && destinationPinsVerified;
        return new(ReceiptSchema, passed ? "CandidateOnly" : "Refused", manifestSha,
            staged.Count, staged.Sum(file => file.Bytes),
            sourcePinsVerified ? "Passed" : "NotPassed",
            destinationPinsVerified ? "Passed" : "NotPassed",
            "NotEstablished", "NotAdmitted",
            staged.OrderBy(file => file.StageRelativePath, StringComparer.Ordinal).ToImmutableArray(),
            diagnostics.ToImmutable());
    }

    /// <summary>Stable UTF-8 receipt bytes; roots, timestamps, and host-specific paths are excluded.</summary>
    public static byte[] SerializeReceipt(Result result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Schema != ReceiptSchema || result.Files.IsDefault || result.Diagnostics.IsDefault)
            throw new InvalidDataException("Toolchain staging receipt is malformed.");
        var canonical = new
        {
            Schema = result.Schema,
            Status = result.Status,
            ManifestSha256 = result.ManifestSha256?.ToLowerInvariant(),
            result.FileCount,
            result.TotalBytes,
            result.SourcePinsVerified,
            result.DestinationPinsVerified,
            result.Provenance,
            result.Admission,
            Files = result.Files.OrderBy(file => file.StageRelativePath, StringComparer.Ordinal)
                .Select(file => new
                {
                    file.Group,
                    file.SourceRelativePath,
                    file.StageRelativePath,
                    file.Bytes,
                    Sha256 = file.Sha256.ToLowerInvariant()
                }),
            Diagnostics = result.Diagnostics
        };
        return JsonSerializer.SerializeToUtf8Bytes(canonical);
    }

    private static void ValidateManifest(Manifest manifest, out long totalBytes)
    {
        if (manifest.Schema != Schema || manifest.Status != "CandidateToolchainPin" ||
            string.IsNullOrWhiteSpace(manifest.Sdk) || manifest.Sdk.Length > 64 ||
            string.IsNullOrWhiteSpace(manifest.Runtime) || manifest.Runtime.Length > 64 ||
            string.IsNullOrWhiteSpace(manifest.HostFxr) || manifest.HostFxr.Length > 64 ||
            manifest.Files.IsDefaultOrEmpty || manifest.Files.Length > MaximumFiles || manifest.TotalBytes < 0)
            throw new InvalidDataException("Toolchain manifest schema, SDK identity, or bounded file set is invalid.");

        HashSet<string> sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> stagePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        totalBytes = 0;
        foreach (ToolchainFile file in manifest.Files)
        {
            if (file.Group is not ("host" or "hostfxr" or "runtime" or "roslyn" or
                "sdk-analyzers" or "framework-analyzers") ||
                file.Bytes < 0 || !IsSha(file.Sha256))
                throw new InvalidDataException("Toolchain file row has an unsupported group or invalid byte/hash pin.");
            string source = SafeRelative(file.SourceRelativePath);
            string stage = SafeRelative(file.StageRelativePath);
            if (!sourcePaths.Add(source) || !stagePaths.Add(stage))
                throw new InvalidDataException("Toolchain manifest contains duplicate source or stage paths.");
            totalBytes = checked(totalBytes + file.Bytes);
            if (totalBytes > MaximumTotalBytes)
                throw new InvalidDataException("Toolchain manifest exceeds its total byte bound.");
        }
        if (totalBytes != manifest.TotalBytes)
            throw new InvalidDataException("Toolchain manifest total byte count differs from its rows.");
        RequireDisjointPaths(sourcePaths, "source");
        RequireDisjointPaths(stagePaths, "stage");
    }

    private static void RequireDisjointPaths(HashSet<string> paths, string role)
    {
        string[] ordered = paths.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        for (int j = i + 1; j < ordered.Length; j++)
            if (ordered[j].StartsWith(ordered[i].TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Toolchain " + role + " file paths overlap as parent and child.");
    }

    private static string ValidateOrdinaryRoot(string path, string role)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidDataException("Toolchain " + role + " root must be an absolute path.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(full) || (File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Toolchain " + role + " root must be an existing ordinary directory.");
        return full;
    }

    private static string SafeUnder(string root, string relative)
    {
        string safe = SafeRelative(relative);
        string full = Path.GetFullPath(Path.Combine(root, safe));
        if (!IsStrictlyUnder(full, root))
            throw new InvalidDataException("Toolchain path escaped its root.");
        return full;
    }

    private static string SafeRelative(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 || Path.IsPathRooted(path) ||
            path.IndexOfAny(['\0', '\r', '\n', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            throw new InvalidDataException("Toolchain relative path is rooted, malformed, or outside its bound.");
        string normalized = path.Replace('\\', '/');
        string[] parts = normalized.Split('/');
        if (parts.Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Toolchain relative path contains an empty or traversal segment.");
        return Path.Combine(parts);
    }

    private static bool IsStrictlyUnder(string path, string root)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return !full.Equals(parent, StringComparison.OrdinalIgnoreCase) &&
            full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnderOrSame(string path, string root) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)).Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), StringComparison.OrdinalIgnoreCase) ||
        IsStrictlyUnder(path, root);

    private static void EnsureNoReparsePoint(string directory)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories))
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Toolchain directory contains a reparse point: " + entry);
    }

    private static void EnsureNoReparsePath(string path, string root)
    {
        string current = Path.GetFullPath(path);
        string parent = Path.GetFullPath(root);
        if (!IsUnderOrSame(current, parent)) throw new InvalidDataException("Toolchain path escaped its expected root.");
        while (!current.Equals(parent, StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(current) || Directory.Exists(current))
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Toolchain path contains a reparse point: " + current);
            current = Path.GetDirectoryName(current) ?? throw new InvalidDataException("Toolchain path escaped its root.");
        }
    }

    private static void CreateDirectoriesUnder(string root, string parent)
    {
        string relative = Path.GetRelativePath(root, parent);
        string current = root;
        foreach (string segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current)) Directory.CreateDirectory(current);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Toolchain destination contains a reparse point: " + current);
        }
    }

    private static string HashFile(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Hash(stream);
    }

    private static string Hash(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool IsSha(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool FixedHex(string actual, string expected) => IsSha(expected) &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(expected));
}
