using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Byte-only preflight for an externally pinned, ordered compiler inventory. It does
/// not parse a response file, execute captured code, infer ownership, or attest Csc execution.
/// </summary>
public static class CscExecutionInventoryV1
{
    private const int MaxManifest = 8 * 1024 * 1024;
    private const long MaxFile = 256L * 1024 * 1024;
    private const long MaxTotal = 1024L * 1024 * 1024;
    private static readonly HashSet<string> Roles = new(StringComparer.Ordinal)
    {
        "response", "source", "reference", "analyzer", "analyzer-config", "additional",
        "embedded", "generated-output", "pe-output", "pdb-output", "ref-output"
    };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public sealed record Entry(int Ordinal, string Role, string Path, long Bytes, string Sha256);
    public sealed record Inventory(string Schema, string Scope, Entry[] Entries);
    public sealed record Result(string Status, string ManifestSha256, int Entries, long Bytes,
        string ResponseSemantics, string Execution, string Ownership, string InputCompleteness);

    public static Result Audit(string workspace, string manifestPath, string expectedManifestSha256)
    {
        if (!IsSha(expectedManifestSha256)) throw new InvalidDataException("External manifest SHA-256 is required.");
        string root = SafeAbsolute(workspace, directory: true);
        string manifest = SafeAbsolute(manifestPath, directory: false);
        byte[] manifestBytes = ReadBounded(manifest, MaxManifest);
        if (Hash(manifestBytes) != expectedManifestSha256) throw new InvalidDataException("Manifest SHA-256 differs from external pin.");
        using (JsonDocument doc = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions { MaxDepth = 16 })) CheckDuplicates(doc.RootElement);
        Inventory inventory = JsonSerializer.Deserialize<Inventory>(manifestBytes, JsonOptions) ?? throw new InvalidDataException("Missing inventory.");
        if (inventory.Schema is not ("circuitweave.csc-execution-inventory/v1" or "circuitweave.csc-execution-inventory/v2") ||
            string.IsNullOrWhiteSpace(inventory.Scope) || inventory.Scope.Length > 2048 ||
            inventory.Entries is not { Length: >= 4 and <= 10000 })
            throw new InvalidDataException("Invalid inventory schema, scope or count.");
        HashSet<string> unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        for (int i = 0; i < inventory.Entries.Length; i++)
        {
            Entry e = inventory.Entries[i] ?? throw new InvalidDataException("Null inventory entry.");
            if (e.Ordinal != i || e.Role is null || !Roles.Contains(e.Role) || !IsSha(e.Sha256) ||
                e.Bytes < 0 || e.Bytes > MaxFile || !ValidRelative(e.Path) || !unique.Add(e.Path) ||
                (e.Role == "ref-output" && inventory.Schema != "circuitweave.csc-execution-inventory/v2"))
                throw new InvalidDataException("Invalid ordinal, role, path, byte count or duplicate inventory path.");
            string stagedPath = Path.Combine(root, e.Path.Replace('/', Path.DirectorySeparatorChar));
            if (string.Equals(stagedPath, manifest, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Manifest must not alias an inventory path.");
            total = checked(total + e.Bytes);
            if (total > MaxTotal) throw new InvalidDataException("Inventory byte budget exceeded.");
        }
        if (inventory.Entries.Count(e => e.Role == "response") != 1 ||
            inventory.Entries.Count(e => e.Role == "pe-output") != 1 ||
            inventory.Entries.Count(e => e.Role == "pdb-output") != 1 ||
            inventory.Entries.Count(e => e.Role == "ref-output") > 1 ||
            !inventory.Entries.Any(e => e.Role == "source") || !inventory.Entries.Any(e => e.Role == "reference"))
            throw new InvalidDataException("Required response, source, reference, PE and PDB inventory absent.");
        // Each occurrence has its own staging path, even when bytes repeat across roles.
        // Path checks and re-reading are drift detection, not an atomic filesystem snapshot.
        for (int pass = 0; pass < 2; pass++)
            foreach (Entry e in inventory.Entries)
            {
                string path = Path.Combine(root, e.Path.Replace('/', Path.DirectorySeparatorChar));
                SafeAbsolute(path, directory: false);
                using FileStream stream = OpenRegular(path);
                if (stream.Length != e.Bytes || HashExact(stream, e.Bytes) != e.Sha256 || stream.Length != e.Bytes)
                    throw new InvalidDataException("Inventory byte mismatch: " + e.Path);
            }
        if (Hash(ReadBounded(SafeAbsolute(manifestPath, directory: false), MaxManifest)) != expectedManifestSha256)
            throw new InvalidDataException("Manifest changed during audit.");
        return new Result("CandidateOnly", expectedManifestSha256, inventory.Entries.Length, total,
            "NotParsed", "NotEstablished", "NotEstablished", "NotEstablished");
    }

    private static bool ValidRelative(string? path) => !string.IsNullOrEmpty(path) && path.Length <= 2048 &&
        !Path.IsPathRooted(path) && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(ValidSegment);
    private static bool ValidSegment(string value)
    {
        if (value.Length == 0 || value is "." or ".." || value.EndsWith(' ') || value.EndsWith('.') ||
            value.Any(c => c < 32 || c == '\u007f' || "<>\"|?*".Contains(c))) return false;
        string stem = value.Split('.')[0];
        return !new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³" }
            .Contains(stem, StringComparer.OrdinalIgnoreCase);
    }
    internal static string SafeAbsolute(string path, bool directory)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path)
            throw new InvalidDataException("Canonical absolute path required.");
        for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked path refused.");
        if (directory != Directory.Exists(path)) throw new InvalidDataException("Wrong input kind.");
        return path;
    }
    private static byte[] ReadBounded(string path, int limit)
    {
        using FileStream s = OpenRegular(path);
        if (s.Length < 1 || s.Length > limit) throw new InvalidDataException("Manifest byte budget exceeded.");
        byte[] b = new byte[(int)s.Length]; s.ReadExactly(b);
        if (s.ReadByte() != -1) throw new InvalidDataException("Manifest changed while reading.");
        return b;
    }
    private static void CheckDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty p in value.EnumerateObject())
            { if (!names.Add(p.Name)) throw new InvalidDataException("Duplicate JSON field."); CheckDuplicates(p.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in value.EnumerateArray()) CheckDuplicates(item);
    }
    private static string Hash(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static string HashExact(Stream stream, long length)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        long remaining = length;
        while (remaining > 0)
        {
            int read = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
            if (read == 0) throw new InvalidDataException("Inventory file ended before its declared byte count.");
            hash.AppendData(buffer, 0, read);
            remaining -= read;
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException("Inventory file exceeds its declared byte count.");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    internal static FileStream OpenRegular(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            // O_NONBLOCK prevents FIFO/device opens from waiting for a peer. Check
            // type on the opened descriptor, not a pathname checked before open.
            int fd = LinuxOpen(path, 0x800 | 0x20000 | 0x80000);
            if (fd < 0) throw new IOException("Cannot open inventory file.", Marshal.GetExceptionForHR(Marshal.GetHRForLastWin32Error()));
            SafeFileHandle handle = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
            try
            {
                if (LinuxStatx(fd, "", 0x1000, 1, out LinuxStatxBuffer info) != 0 ||
                    (info.Mask & 1) == 0 || (info.Mode & 0xf000) != 0x8000)
                    throw new InvalidDataException("Inventory input must be a regular file.");
                return new FileStream(handle, FileAccess.Read, 65536, isAsync: false);
            }
            catch { handle.Dispose(); throw; }
        }
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Regular-file verification is supported on Windows and Linux only.");
        FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        if (WindowsGetFileType(file.SafeFileHandle) == 1) return file; // FILE_TYPE_DISK
        file.Dispose();
        throw new InvalidDataException("Inventory input must be a regular file.");
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxStatxBuffer
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(28)] public ushort Mode;
    }
    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int LinuxOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int LinuxStatx(int fd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags, uint mask, out LinuxStatxBuffer result);
    [DllImport("kernel32.dll", EntryPoint = "GetFileType", SetLastError = true)]
    private static extern uint WindowsGetFileType(SafeFileHandle handle);
    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
