using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Read-only validation of the *currently selected* Studio CAS bundle before
/// moving its stable pointer. This is file integrity only: neither a proof
/// verifier nor a replacement for the owned coordinator or EXT15 preflight.
/// </summary>
internal static class StudioCurrentSnapshotIntegrity
{
    private const int MaxFiles = StudioSnapshotPublisher.MaximumSnapshotFiles;
    private const long MaxArtifactBytes = 32L * 1024 * 1024;
    private const long MaxTotalBytes = 128L * 1024 * 1024;
    internal const int MaxManifestBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions ManifestReadOptions = new(StudioVisualizationJson.Options)
    {
        AllowDuplicateProperties = false
    };

    internal static async Task<byte[]> ReadManifestAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw Refuse("Linked manifest.");
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = stream.Length;
        if (length is < 1 or > MaxManifestBytes) throw Refuse("Invalid Studio manifest length.");
        byte[] bytes = new byte[(int)length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (await stream.ReadAsync(bytes.AsMemory(0, 1), token).ConfigureAwait(false) != 0 ||
            stream.Length != length) throw Refuse("Studio manifest changed during read.");
        return bytes;
    }

    internal static async Task<string> ReadArtifactShaAsync(string path, long expectedLength, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (expectedLength is < 1 or > MaxArtifactBytes ||
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw Refuse("Invalid or linked CAS artifact.");
        await using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length != expectedLength)
            throw Refuse("CAS artifact length differs from its expected length.");
        using IncrementalHash sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long remaining = expectedLength;
            while (remaining > 0)
            {
                int count = (int)Math.Min(remaining, buffer.Length);
                await stream.ReadExactlyAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                sha.AppendData(buffer.AsSpan(0, count));
                remaining -= count;
            }
            if (await stream.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0 ||
                stream.Length != expectedLength)
                throw Refuse("CAS artifact changed during read.");
            return Convert.ToHexStringLower(sha.GetHashAndReset());
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    internal static void RequireUnlinkedDirectory(string path)
    {
        for (DirectoryInfo? candidate = new(path); candidate is not null; candidate = candidate.Parent)
            if (!candidate.Exists || (candidate.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("CAS directory or ancestor is absent or linked.");
    }

    public static async Task VerifyAsync(string workspaceRoot,
        StudioProjectManifest current, byte[] pointerBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (current.Artifacts is null || current.Artifacts.Count is < 1 or > MaxFiles ||
            current.DefaultGraphArtifactId is null)
            throw Refuse("Current project pointer has no bounded artifact inventory.");

        string? folderHash = null;
        HashSet<string> ids = new(StringComparer.Ordinal);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (StudioArtifactReference? item in current.Artifacts)
        {
            if (item is null || !ValidName(item.Id) || !ids.Add(item.Id) ||
                item.Sha256 is null || !Digest(item.Sha256) ||
                item.ByteLength is null or < 1 or > MaxArtifactBytes ||
                !Enum.IsDefined(item.Kind))
                throw Refuse("Current project pointer has malformed or duplicated artifact identities.");
            string? relative = item.RelativePath;
            string[] parts = relative?.Split('/') ?? [];
            if (parts.Length != 3 || parts[0] != "snapshots" ||
                !Digest(parts[1]) || !ValidFileName(parts[2]) ||
                !names.Add(parts[2]) || parts[2] == "studio.project.json")
                throw Refuse("Current project pointer has unsafe, inconsistent or duplicated CAS paths.");
            if (folderHash is null)
                folderHash = parts[1];
            if (folderHash != parts[1])
                throw Refuse("Current project pointer mixes different snapshots.");
        }

        string snapshot = Path.Combine(workspaceRoot, "snapshots", folderHash!);
        RequireUnlinkedDirectory(snapshot);

        // A snapshot includes unindexed supplementary bytes. Hash the COMPLETE
        // directory, not only references visible to Studio, so a changed raw
        // report or sidecar cannot be hidden behind an intact visible manifest.
        string[] actual = Directory.EnumerateFileSystemEntries(snapshot).Take(MaxFiles + 1).ToArray();
        if (actual.Length is < 2 or > MaxFiles)
            throw Refuse("Current CAS snapshot has an unexpected file count.");

        SortedDictionary<string, (long Length, string Sha256)> found =
            new(StringComparer.Ordinal);
        Dictionary<string, (long Length, DateTime Written, string Sha256)> inventory = new(StringComparer.Ordinal);
        names.Clear();
        byte[]? originalManifest = null;
        long totalBytes = 0;
        foreach (string path in actual)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            if (!ValidFileName(name) || !names.Add(name) || !File.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw Refuse("Current CAS snapshot contains unsafe, duplicate, linked or nonfile payload.");

            FileInfo info = new(path);
            if (info.Length is < 1 or > MaxArtifactBytes ||
                totalBytes > MaxTotalBytes - info.Length)
                throw Refuse("Current CAS snapshot exceeds the bounded payload budget.");
            totalBytes += info.Length;

            string sha;
            if (name == "studio.project.json")
            {
                if (info.Length > MaxManifestBytes)
                    throw Refuse("Current CAS manifest is oversized.");
                originalManifest = await ReadManifestAsync(path, cancellationToken)
                    .ConfigureAwait(false);
                if (originalManifest.LongLength != info.Length)
                    throw Refuse("Current CAS manifest changed length.");
                sha = Sha(originalManifest);
            }
            else
            {
                sha = await ReadArtifactShaAsync(path, info.Length, cancellationToken).ConfigureAwait(false);
            }
            if (!found.TryAdd(name, (info.Length, sha)))
                throw Refuse("Current CAS snapshot contains duplicate filenames.");
            inventory.Add(name, (info.Length, info.LastWriteTimeUtc, sha));
        }
        if (originalManifest is null)
            throw Refuse("Current CAS snapshot has no self-contained manifest.");

        StringBuilder address = new("CircuitWeave/StudioSnapshot/v2\n");
        foreach (KeyValuePair<string, (long Length, string Sha256)> entry in found)
            address.Append(entry.Key).Append(':').Append(entry.Value.Length)
                .Append(':').Append(entry.Value.Sha256).Append('\n');
        string reconstructed = Sha(Encoding.UTF8.GetBytes(address.ToString()));
        if (reconstructed != folderHash)
            throw Refuse("Current CAS directory bytes do not match the content address.");

        foreach (StudioArtifactReference item in current.Artifacts)
        {
            string name = item.RelativePath.Split('/')[2];
            if (!found.TryGetValue(name, out (long Length, string Sha256) actualFile) ||
                actualFile.Length != item.ByteLength ||
                actualFile.Sha256 != item.Sha256)
                throw Refuse("Current CAS artifact does not match the Studio pointer.");
        }

        try
        {
            StudioProjectManifest? detached = JsonSerializer.Deserialize<StudioProjectManifest>(
                originalManifest, ManifestReadOptions);
            if (detached is null || detached.SchemaVersion != StudioVisualizationSchemas.Project ||
                detached.ProjectId != current.ProjectId ||
                detached.Artifacts is null || detached.Artifacts.Count != current.Artifacts.Count ||
                detached.Artifacts.Any(a => a is null || !ValidFileName(a.RelativePath)))
                throw Refuse("Current snapshot's self-contained manifest is invalid.");

            string prefix = "snapshots/" + folderHash + "/";
            StudioProjectManifest reconstructedPointer = detached with
            {
                Artifacts = detached.Artifacts.Select(a =>
                    a with { RelativePath = prefix + a.RelativePath }).ToArray()
            };
            if (!StudioVisualizationJson.Serialize(reconstructedPointer).AsSpan()
                .SequenceEqual(pointerBytes))
                throw Refuse("Current stable pointer is not the manifest of its CAS snapshot.");
        }
        catch (JsonException)
        {
            throw Refuse("Current snapshot's internal manifest is malformed.");
        }

        await RequireUnchangedInventoryAsync(snapshot, inventory, cancellationToken).ConfigureAwait(false);
    }

    // Consumes the caller's bounded inventory. Metadata alone is not an identity:
    // a same-length replacement can preserve its timestamp on several filesystems.
    // Rehash every retained entry before accepting the content address.
    internal static async Task RequireUnchangedInventoryAsync(string snapshot,
        Dictionary<string, (long Length, DateTime Written, string Sha256)> inventory,
        CancellationToken cancellationToken)
    {
        // A supplementary file can appear or disappear while other artifacts
        // are hashed. Recheck the bounded inventory before accepting its address.
        cancellationToken.ThrowIfCancellationRequested();
        RequireUnlinkedDirectory(snapshot);
        foreach (string path in Directory.EnumerateFileSystemEntries(snapshot).Take(MaxFiles + 1))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            FileInfo file = new(path);
            if (!inventory.Remove(name, out var expected) || !file.Exists ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                file.Length != expected.Length || file.LastWriteTimeUtc != expected.Written)
                throw Refuse("CAS snapshot inventory changed during verification.");
            string actualSha = await ReadArtifactShaAsync(path, expected.Length, cancellationToken)
                .ConfigureAwait(false);
            if (actualSha != expected.Sha256)
                throw Refuse("CAS snapshot bytes changed during verification.");
        }
        if (inventory.Count != 0)
            throw Refuse("CAS snapshot lost files during verification.");
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static bool ValidName(string? name) =>
        name is { Length: >= 1 and <= 64 } &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool ValidFileName(string? name) =>
        name is { Length: >= 1 and <= 120 } &&
        !name.StartsWith('.') && !name.EndsWith('.') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    private static bool Digest(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static StudioVisualizationException Refuse(string message) =>
        new("CWSP1309: " + message);
}
