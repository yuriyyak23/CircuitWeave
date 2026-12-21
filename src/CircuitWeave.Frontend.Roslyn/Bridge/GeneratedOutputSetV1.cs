using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Compares generated-output inventory roles with a separately pinned, path-preserving
/// snapshot. This checks byte-set completeness only; it does not establish generator or
/// compiler execution, ownership, or provenance of either external pin.
/// </summary>
public static class GeneratedOutputSetV1
{
    private const int MaxManifest = 8 * 1024 * 1024;
    private const int MaxSnapshotEntries = 10000;
    private const int MaxSnapshotDepth = 128;
    private sealed record Item(int InventoryOrdinal, string Path, long Bytes, string Sha256);
    private sealed record Set(string Schema, Item[] Entries);
    public sealed record Result(string Status, string SetManifestSha256, int Files, long Bytes,
        string Execution, string Provenance);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    /// <param name="snapshotRootRelative">Directory inside workspace containing the generated tree.</param>
    /// <remarks>Both manifest digests must be supplied by the caller independently of these files.</remarks>
    public static Result Audit(string workspace, string inventoryPath, string inventorySha256,
        string setManifestPath, string setManifestSha256, string snapshotRootRelative)
    {
        string root = CscExecutionInventoryV1.SafeAbsolute(workspace, directory: true);
        if (!ValidRelative(snapshotRootRelative) || !IsSha(setManifestSha256))
            throw new InvalidDataException("Invalid snapshot root or missing external generated-set pin.");

        // The inventory and set digests are caller-supplied pins. This focused check
        // reads only generated-output staging paths; other input roles remain the
        // responsibility of CscExecutionInventoryV1.Audit.
        byte[] inventoryBytes = ReadPinned(inventoryPath, inventorySha256, MaxManifest, "Inventory");
        CscExecutionInventoryV1.Inventory inventory = Deserialize<CscExecutionInventoryV1.Inventory>(inventoryBytes);
        byte[] setBytes = ReadPinned(setManifestPath, setManifestSha256, MaxManifest, "Generated-set manifest");
        string inventoryFull = CscExecutionInventoryV1.SafeAbsolute(inventoryPath, directory: false);
        string setFull = CscExecutionInventoryV1.SafeAbsolute(setManifestPath, directory: false);
        if (SamePath(inventoryFull, setFull))
            throw new InvalidDataException("Inventory and generated-set manifest must be distinct files.");
        Set set = Deserialize<Set>(setBytes);
        if (set.Schema != "circuitweave.generated-output-set/v1" || set.Entries is not { Length: > 0 and <= 10000 })
            throw new InvalidDataException("Invalid generated-output set schema or count.");

        if (inventory.Schema is not ("circuitweave.csc-execution-inventory/v1" or "circuitweave.csc-execution-inventory/v2") ||
            inventory.Entries is not { Length: >= 4 and <= 10000 })
            throw new InvalidDataException("Invalid pinned inventory schema or count.");
        if (inventory.Entries.Any(e => e is null || e.Ordinal < 0 || e.Ordinal >= inventory.Entries.Length))
            throw new InvalidDataException("Null or out-of-range pinned inventory row.");
        CscExecutionInventoryV1.Entry[] expectedRows = inventory.Entries.Where(e => e.Role == "generated-output").ToArray();
        if (expectedRows.Length == 0 || set.Entries.Length != expectedRows.Length)
            throw new InvalidDataException("Generated-output set cardinality differs from inventory roles.");
        HashSet<int> seenOrdinals = new HashSet<int>();
        HashSet<string> seenPaths = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        for (int i = 0; i < set.Entries.Length; i++)
        {
            Item row = set.Entries[i] ?? throw new InvalidDataException("Null generated-set row.");
            if (row.InventoryOrdinal < 0 || row.InventoryOrdinal >= inventory.Entries.Length ||
                !seenOrdinals.Add(row.InventoryOrdinal) || !ValidRelative(row.Path) || !seenPaths.Add(row.Path) ||
                row.Bytes < 0 || !IsSha(row.Sha256))
                throw new InvalidDataException("Invalid or duplicate generated-set row.");
            CscExecutionInventoryV1.Entry role = inventory.Entries[row.InventoryOrdinal];
            if (role.Ordinal != row.InventoryOrdinal || role.Role != "generated-output" ||
                !ValidRelative(role.Path) || role.Bytes != row.Bytes || !IsSha(role.Sha256) || role.Sha256 != row.Sha256)
                throw new InvalidDataException("Generated-set row does not match its inventory role bytes.");
            VerifyRoleStage(root, role);
            total = checked(total + row.Bytes);
            if (total > 1024L * 1024 * 1024) throw new InvalidDataException("Generated-set byte budget exceeded.");
        }

        string snapshot = CscExecutionInventoryV1.SafeAbsolute(
            Path.Combine(root, snapshotRootRelative.Replace('/', Path.DirectorySeparatorChar)), directory: true);
        if (IsWithin(snapshot, inventoryFull) || IsWithin(snapshot, setFull))
            throw new InvalidDataException("Pinned manifests must be outside the generated snapshot.");

        // Enumerate only the separately sealed workspace snapshot. OriginalPath values
        // and any live compiler/model paths are intentionally not consulted here.
        HashSet<string> files = new HashSet<string>(StringComparer.Ordinal);
        Stack<(string Path, int Depth)> pending = new Stack<(string Path, int Depth)>(); pending.Push((snapshot, 0));
        int directories = 0;
        while (pending.TryPop(out (string Path, int Depth) node))
        {
            foreach (string child in Directory.EnumerateFileSystemEntries(node.Path))
            {
                FileAttributes attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Linked entry refused in generated snapshot.");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (++directories > MaxSnapshotEntries || node.Depth >= MaxSnapshotDepth)
                        throw new InvalidDataException("Generated snapshot directory budget exceeded.");
                    pending.Push((child, node.Depth + 1)); continue;
                }
                string canonical = CscExecutionInventoryV1.SafeAbsolute(child, directory: false);
                string relative = Path.GetRelativePath(snapshot, canonical).Replace(Path.DirectorySeparatorChar, '/');
                if (!ValidRelative(relative) || !files.Add(relative) || files.Count > MaxSnapshotEntries)
                    throw new InvalidDataException("Invalid or colliding file in generated snapshot.");
            }
        }
        HashSet<string> expectedPaths = set.Entries.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
        if (!files.SetEquals(expectedPaths)) throw new InvalidDataException("Generated snapshot has missing or extra files.");

        foreach (Item row in set.Entries)
        {
            string file = Path.Combine(snapshot, row.Path.Replace('/', Path.DirectorySeparatorChar));
            using FileStream stream = CscExecutionInventoryV1.OpenRegular(CscExecutionInventoryV1.SafeAbsolute(file, directory: false));
            if (stream.Length != row.Bytes || HashExact(stream, row.Bytes) != row.Sha256 || stream.Length != row.Bytes)
                throw new InvalidDataException("Generated snapshot bytes differ from pinned set: " + row.Path);
        }
        HashSet<string> after = new HashSet<string>(StringComparer.Ordinal);
        pending.Push((snapshot, 0)); directories = 0;
        while (pending.TryPop(out (string Path, int Depth) node))
            foreach (string child in Directory.EnumerateFileSystemEntries(node.Path))
            {
                FileAttributes attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked entry appeared during generated snapshot audit.");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (++directories > MaxSnapshotEntries || node.Depth >= MaxSnapshotDepth)
                        throw new InvalidDataException("Generated snapshot directory budget exceeded during audit.");
                    pending.Push((child, node.Depth + 1)); continue;
                }
                string relative = Path.GetRelativePath(snapshot, CscExecutionInventoryV1.SafeAbsolute(child, directory: false))
                    .Replace(Path.DirectorySeparatorChar, '/');
                if (!after.Add(relative) || after.Count > MaxSnapshotEntries) throw new InvalidDataException("Colliding or excessive path appeared during generated snapshot audit.");
            }
        if (!after.SetEquals(expectedPaths)) throw new InvalidDataException("Generated snapshot changed during audit.");
        foreach (Item row in set.Entries)
        {
            string file = Path.Combine(snapshot, row.Path.Replace('/', Path.DirectorySeparatorChar));
            using FileStream stream = CscExecutionInventoryV1.OpenRegular(CscExecutionInventoryV1.SafeAbsolute(file, directory: false));
            if (stream.Length != row.Bytes || HashExact(stream, row.Bytes) != row.Sha256 || stream.Length != row.Bytes)
                throw new InvalidDataException("Generated snapshot bytes changed during audit: " + row.Path);
            VerifyRoleStage(root, inventory.Entries[row.InventoryOrdinal]);
        }
        _ = ReadPinned(inventoryPath, inventorySha256, MaxManifest, "Inventory");
        if (Hash(ReadPinned(setManifestPath, setManifestSha256, MaxManifest, "Generated-set manifest")) != setManifestSha256)
            throw new InvalidDataException("Generated-set manifest changed during audit.");
        return new Result("SnapshotSetMatched", setManifestSha256, set.Entries.Length, total,
            "NotEstablished", "NotEstablished");
    }

    private static void VerifyRoleStage(string root, CscExecutionInventoryV1.Entry role)
    {
        string stagedPath = Path.Combine(root, role.Path.Replace('/', Path.DirectorySeparatorChar));
        using FileStream staged = CscExecutionInventoryV1.OpenRegular(CscExecutionInventoryV1.SafeAbsolute(stagedPath, directory: false));
        if (staged.Length != role.Bytes || HashExact(staged, role.Bytes) != role.Sha256 || staged.Length != role.Bytes)
            throw new InvalidDataException("Generated role staging bytes differ from pinned inventory: " + role.Path);
    }

    private static T Deserialize<T>(byte[] bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        CheckDuplicates(doc.RootElement);
        return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new InvalidDataException("Missing generated-set document.");
    }
    private static byte[] ReadPinned(string path, string sha, int limit, string label)
    {
        CscExecutionInventoryV1.SafeAbsolute(path, directory: false);
        using FileStream stream = CscExecutionInventoryV1.OpenRegular(path);
        if (stream.Length is < 1 || stream.Length > limit) throw new InvalidDataException(label + " byte budget exceeded.");
        byte[] bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || Hash(bytes) != sha) throw new InvalidDataException(label + " differs from external pin.");
        return bytes;
    }
    private static string HashExact(Stream stream, long length)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536]; long remaining = length;
        while (remaining > 0)
        {
            int n = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
            if (n == 0) throw new InvalidDataException("Generated snapshot ended early.");
            hash.AppendData(buffer, 0, n); remaining -= n;
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("Generated snapshot exceeds declared bytes.");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
    private static void CheckDuplicates(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object)
        { HashSet<string> names = new HashSet<string>(StringComparer.Ordinal); foreach (JsonProperty p in e.EnumerateObject()) { if (!names.Add(p.Name)) throw new InvalidDataException("Duplicate JSON field."); CheckDuplicates(p.Value); } }
        else if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement x in e.EnumerateArray()) CheckDuplicates(x);
    }
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool SamePath(string left, string right) => string.Equals(left, right,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static bool IsWithin(string directory, string path)
    {
        string prefix = Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;
        return SamePath(directory, path) || path.StartsWith(prefix,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
    private static bool ValidRelative(string? path) => !string.IsNullOrEmpty(path) && path.Length <= 2048 &&
        !Path.IsPathRooted(path) && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(s => s.Length > 0 && s is not ("." or "..") && !s.EndsWith(' ') && !s.EndsWith('.') &&
            !s.Any(c => c < 32 || c == '\u007f' || "<>\"|?*".Contains(c)) &&
            !new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }
                .Contains(s.Split('.')[0], StringComparer.OrdinalIgnoreCase));
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
