using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Copies an externally pinned, complete offline restore closure (SDK/MSBuild,
/// targeting packs and package cache) into a fresh sandbox. This does not claim
/// that the closure is complete: completeness is an externally reviewed pin.
/// </summary>
public static class CscOfflineRestoreClosureStagerV1
{
    public const string Schema = "circuitweave.windows-offline-restore-closure/v1";
    public const string ReceiptSchema = "circuitweave.windows-offline-restore-staging-receipt/v1";
    public const int MaximumFiles = 100_000;
    public const int MaximumManifestBytes = 16 * 1024 * 1024;
    public const long MaximumTotalBytes = 16L * 1024 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public sealed record FilePin(string Group, string SourceRelativePath, string StageRelativePath, long Bytes, string Sha256);
    public sealed record Manifest(string Schema, string Status, string SdkVersion, string RuntimeVersion,
        string Architecture, string NuGetPackagesRelativePath, ImmutableArray<FilePin> Files, long TotalBytes);
    public sealed record Request(ReadOnlyMemory<byte> ManifestBytes, string ExpectedManifestSha256,
        string SourceRoot, string SandboxRoot, string DestinationRoot);
    public sealed record Result(string Schema, string Status, string ManifestSha256, string SdkVersion,
        int FileCount, long TotalBytes, string SourcePinsVerified, string DestinationPinsVerified,
        string ClosureCompleteness, string Provenance, ImmutableArray<FilePin> Files,
        ImmutableArray<string> Diagnostics);

    public static Result Stage(Request request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? manifestHash = null;
        ImmutableArray<FilePin>.Builder files = ImmutableArray.CreateBuilder<FilePin>();
        ImmutableArray<string>.Builder diagnostics = ImmutableArray.CreateBuilder<string>();
        bool sourceOk = false, destinationOk = false;
        string sdk = "Unknown";
        string? ownedDestination = null;
        bool destinationWasFresh = false;
        try
        {
            if (request.ManifestBytes.Length is <= 0 or > MaximumManifestBytes)
                throw new InvalidDataException("Manifest is empty or over its byte limit.");
            manifestHash = Hash(request.ManifestBytes.Span);
            if (!FixedHex(manifestHash, request.ExpectedManifestSha256))
                throw new InvalidDataException("Manifest SHA-256 differs from the external pin.");
            RejectDuplicateJsonProperties(request.ManifestBytes.Span);
            Manifest manifest = JsonSerializer.Deserialize<Manifest>(request.ManifestBytes.Span, JsonOptions)
                ?? throw new InvalidDataException("Manifest is empty.");
            sdk = manifest.SdkVersion;
            ValidateManifest(manifest);
            string sourceRoot = OrdinaryRoot(request.SourceRoot);
            string sandboxRoot = OrdinaryRoot(request.SandboxRoot);
            string destinationRoot = OrdinaryRoot(request.DestinationRoot);
            if (!Under(destinationRoot, sandboxRoot) || SameOrUnder(sourceRoot, destinationRoot))
                throw new InvalidDataException("Destination must be below sandbox and disjoint from source.");
            NoReparsePath(destinationRoot, sandboxRoot);
            if (Directory.EnumerateFileSystemEntries(destinationRoot).Any())
                throw new InvalidDataException("Destination must be fresh and empty.");
            ownedDestination = destinationRoot;
            destinationWasFresh = true;

            List<(FilePin Pin, string Source, string Destination)> plan = new List<(FilePin Pin, string Source, string Destination)>();
            foreach (FilePin pin in manifest.Files)
            {
                OrdinaryRoot(request.SourceRoot);
                string source = SafeUnder(sourceRoot, pin.SourceRelativePath);
                string destination = SafeUnder(destinationRoot, pin.StageRelativePath);
                if (SameOrUnder(source, destinationRoot))
                    throw new InvalidDataException("Pinned source file is inside the destination tree.");
                NoReparsePath(source, sourceRoot);
                FileInfo info = new FileInfo(source);
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != pin.Bytes || !FixedHex(HashFile(source), pin.Sha256))
                    throw new InvalidDataException("Source pin mismatch: " + pin.SourceRelativePath);
                plan.Add((pin, source, destination));
            }
            sourceOk = true;
            foreach ((FilePin Pin, string Source, string Destination) item in plan)
            {
                OrdinaryRoot(request.SandboxRoot);
                NoReparsePath(item.Source, sourceRoot);
                string parent = Path.GetDirectoryName(item.Destination)!;
                MakeDirectories(destinationRoot, parent);
                NoReparsePath(parent, destinationRoot);
                using FileStream input = new(item.Source, FileMode.Open, FileAccess.Read, FileShare.Read);
                using FileStream output = new(item.Destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
                output.Flush(true);
                output.Dispose();
                if (new FileInfo(item.Destination).Length != item.Pin.Bytes || !FixedHex(HashFile(item.Destination), item.Pin.Sha256))
                    throw new InvalidDataException("Destination pin mismatch: " + item.Pin.StageRelativePath);
                files.Add(item.Pin with { Sha256 = item.Pin.Sha256.ToLowerInvariant() });
            }
            destinationOk = files.Count == manifest.Files.Length;
            if (!destinationOk) throw new InvalidDataException("Destination file count mismatch.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException or FormatException or OverflowException or NotSupportedException)
        {
            diagnostics.Add(ex.GetType().Name + ":" + ex.Message);
            if (destinationWasFresh && ownedDestination is not null)
            {
                try { DeleteOwnedTree(ownedDestination); files.Clear(); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                { diagnostics.Add("CleanupFailed:" + cleanup.GetType().Name); }
            }
        }
        bool passed = diagnostics.Count == 0 && sourceOk && destinationOk;
        return new(ReceiptSchema, passed ? "CandidateOnly" : "Refused", manifestHash, sdk, files.Count,
            files.Sum(f => f.Bytes), sourceOk ? "Passed" : "NotPassed", destinationOk ? "Passed" : "NotPassed",
            "NotEstablished", "NotEstablished", files.OrderBy(f => f.StageRelativePath, StringComparer.Ordinal).ToImmutableArray(), diagnostics.ToImmutable());
    }

    private static void ValidateManifest(Manifest m)
    {
        if (m is null || m.Files.IsDefault || m.Schema != Schema || m.Status != "CandidateOfflineRestoreClosurePin" || string.IsNullOrWhiteSpace(m.SdkVersion) ||
            string.IsNullOrWhiteSpace(m.RuntimeVersion) || m.Architecture != "x64" || string.IsNullOrWhiteSpace(m.NuGetPackagesRelativePath) ||
            m.Files.IsDefaultOrEmpty || m.Files.Length > MaximumFiles || m.TotalBytes is < 0 or > MaximumTotalBytes)
            throw new InvalidDataException("Manifest identity or bounds are invalid.");
        SafeRelative(m.NuGetPackagesRelativePath);
        HashSet<string> src = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> dst = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (FilePin f in m.Files)
        {
            if (f is null || f.Group is not ("sdk" or "host" or "shared-framework" or "reference-pack" or "sdk-manifest" or "nuget-package") ||
                f.Bytes < 0 || f.Sha256 is null || f.Sha256.Length != 64 || !f.Sha256.All(Uri.IsHexDigit) ||
                f.SourceRelativePath is null || f.StageRelativePath is null) throw new InvalidDataException("Invalid file row.");
            if (!src.Add(SafeRelative(f.SourceRelativePath)) || !dst.Add(SafeRelative(f.StageRelativePath))) throw new InvalidDataException("Duplicate file path.");
            total = checked(total + f.Bytes);
            if (total > MaximumTotalBytes) throw new InvalidDataException("Closure exceeds total byte limit.");
        }
        if (total != m.TotalBytes) throw new InvalidDataException("TotalBytes differs from rows.");
        CheckDisjoint(src); CheckDisjoint(dst);
        string nuget = SafeRelative(m.NuGetPackagesRelativePath).Replace(Path.DirectorySeparatorChar, '/');
        if (!dst.Any(path => path.Replace(Path.DirectorySeparatorChar, '/').StartsWith(nuget.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("NuGet package cache is not present in the staged closure.");
    }
    private static void CheckDisjoint(HashSet<string> paths)
    {
        string[] ordered = paths.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        HashSet<string> terminals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in ordered)
        {
            string[] segments = path.Replace(Path.DirectorySeparatorChar, '/').Split('/');
            string current = "";
            foreach (string segment in segments)
            {
                current = current.Length == 0 ? segment : current + "/" + segment;
                if (!current.Equals(path.Replace(Path.DirectorySeparatorChar, '/'), StringComparison.OrdinalIgnoreCase) && terminals.Contains(current))
                    throw new InvalidDataException("Overlapping file paths.");
            }
            terminals.Add(path.Replace(Path.DirectorySeparatorChar, '/'));
        }
    }
    private static string SafeRelative(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 1024 || value.Contains(':') || value.Contains('\\') || value.StartsWith('/') || value.Contains('\0'))
            throw new InvalidDataException("Invalid relative path.");
        string[] parts = value.Split('/');
        if (parts.Any(p => p.Length == 0 || p is "." or ".." || p.EndsWith(' ') || p.EndsWith('.') ||
            p.Any(c => c < 32 || "<>\"|?*".Contains(c)) || IsReservedWindowsName(p)))
            throw new InvalidDataException("Invalid or Windows-aliased relative path segment.");
        return string.Join(Path.DirectorySeparatorChar, parts);
    }
    private static bool IsReservedWindowsName(string segment)
    {
        string stem = segment.Split('.')[0];
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase)) return true;
        return stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
            ((stem[3] >= '1' && stem[3] <= '9') || stem[3] is '\u00B9' or '\u00B2' or '\u00B3');
    }
    private static string OrdinaryRoot(string path)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(full)) throw new InvalidDataException("Root missing.");
        string current = Path.GetPathRoot(full)!;
        foreach (string part in full[Path.GetPathRoot(full)!.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Root path contains a reparse point: " + current);
        }
        return full;
    }
    private static string SafeUnder(string root, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(root, SafeRelative(relative)));
        if (!Under(full, root)) throw new InvalidDataException("Path escaped root.");
        return full;
    }
    private static bool Under(string path, string root)
    {
        string normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string prefix = normalizedRoot.EndsWith(Path.DirectorySeparatorChar) ? normalizedRoot : normalizedRoot + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
    private static bool SameOrUnder(string path, string root) => string.Equals(path, root, StringComparison.OrdinalIgnoreCase) || Under(path, root);
    private static void NoReparsePath(string path, string root)
    {
        string current = path;
        while (SameOrUnder(current, root))
        {
            if (!Directory.Exists(current) && !File.Exists(current)) throw new FileNotFoundException("Path component missing.", current);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Reparse point refused: " + current);
            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase)) break;
            current = Path.GetDirectoryName(current)!;
        }
    }
    private static void DeleteOwnedTree(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (string entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Refusing cleanup across reparse point.");
        Directory.Delete(root, recursive: true);
    }
    private static void RejectDuplicateJsonProperties(ReadOnlySpan<byte> json)
    {
        Stack<HashSet<string>?> stack = new Stack<HashSet<string>?>();
        Utf8JsonReader reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false, MaxDepth = 64 });
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject: stack.Push(new HashSet<string>(StringComparer.Ordinal)); break;
                case JsonTokenType.StartArray: stack.Push(null); break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray: stack.Pop(); break;
                case JsonTokenType.PropertyName:
                    if (stack.Count == 0 || stack.Peek() is not { } names || !names.Add(reader.GetString()!))
                        throw new InvalidDataException("Manifest contains duplicate or misplaced JSON properties.");
                    break;
            }
        }
    }
    private static void MakeDirectories(string root, string parent)
    {
        string relative = Path.GetRelativePath(root, parent);
        string current = root;
        foreach (string part in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!Directory.Exists(current)) Directory.CreateDirectory(current);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Destination reparse point.");
        }
    }
    private static string HashFile(string path) { using FileStream s = new(path, FileMode.Open, FileAccess.Read, FileShare.Read); return Hash(s); }
    private static string Hash(Stream s) => Convert.ToHexStringLower(SHA256.HashData(s));
    private static string Hash(ReadOnlySpan<byte> b) => Convert.ToHexStringLower(SHA256.HashData(b));
    private static bool FixedHex(string a, string b) => b is { Length: 64 } && b.All(Uri.IsHexDigit) && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(a), Convert.FromHexString(b));
}
