using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>
/// Owns a fresh, unique leaf under an existing caller-owned canonical parent.
/// The receipt is a tamper-detection checksum, NOT a source verifier or attestation.
/// </summary>
public sealed class HardwareBuildSessionFactory : IHardwareBuildSessionFactory
{
    public const string Schema = "cw.build-session/v1";
    private const string Marker = ".cw-int05-session.json";

    public HardwareBuildSession Create(string workspaceRoot, HwToolchainIdentity toolchain,
        string sourceInputsDigest, string bindingsLockDigest, string targetDigest)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        string parent = RequireCanonicalDirectory(workspaceRoot);
        if (!HardwareBuildSession.IsSha256(sourceInputsDigest) ||
            !HardwareBuildSession.IsSha256(bindingsLockDigest) ||
            !HardwareBuildSession.IsSha256(targetDigest))
            throw new InvalidOperationException("CWO0803: All session input digests must be canonical SHA-256.");

        // Random leaf, not an existing mutable output. A caller cannot name a reused session.
        string sessionId = "cw-int05-" + Guid.NewGuid().ToString("N");
        string leaf = Path.Combine(parent, sessionId);
        if (File.Exists(leaf) || Directory.Exists(leaf))
            throw new IOException("CWO0803: Session leaf already exists.");
        Directory.CreateDirectory(leaf);
        try
        {
            var session = new HardwareBuildSession(sessionId, leaf, toolchain,
                sourceInputsDigest, bindingsLockDigest, targetDigest);
            session.Validate();
            byte[] receipt = CanonicalReceipt(session);
            string sha = Hash(receipt);
            string marker = Path.Combine(leaf, Marker);
            using (var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write,
                       FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(receipt);
                stream.Flush(flushToDisk: true);
            }
            HardwareBuildSession owned = session with { OwnedReceiptSha256 = sha };
            owned.Validate();
            return owned;
        }
        catch
        {
            // Never recursively remove a directory that could have acquired unknown contents.
            if (Directory.Exists(leaf) && !Directory.EnumerateFileSystemEntries(leaf).Any())
                Directory.Delete(leaf);
            throw;
        }
    }

    /// <summary>
    /// Recheck before and after an execution. Does not trust a JSON file merely
    /// because it contains a valid hash, and rejects a linked marker or ancestor.
    /// </summary>
    public static void Recheck(HardwareBuildSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!HardwareBuildSession.IsSha256(session.OwnedReceiptSha256))
            throw new InvalidOperationException("CWO0803: Missing factory session receipt digest.");
        // Legacy Validate does path and pin checks; avoid recursive OwnedReceiptSha256 checking.
        (session with { OwnedReceiptSha256 = null }).Validate();
        string marker = Path.Combine(session.WorkspaceRoot, Marker);
        if (!File.Exists(marker) || (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("CWO0803: Session receipt missing or linked.");
        var info = new FileInfo(marker);
        if (info.Length is <= 0 or > 8192)
            throw new InvalidOperationException("CWO0803: Invalid session receipt size.");
        byte[] expected = CanonicalReceipt(session);
        byte[] observed = File.ReadAllBytes(marker);
        if (!observed.AsSpan().SequenceEqual(expected) ||
            Hash(expected) != session.OwnedReceiptSha256)
            throw new InvalidOperationException("CWO0803: Session receipt or immutable pins changed.");
    }

    /// <summary>
    /// Cleanup only an idle, byte-matched receipt-only session. Refuse all
    /// unexpected artifacts (including linked entries) instead of recursive deletion.
    /// </summary>
    public static void DeleteEmptyOwnedSession(HardwareBuildSession session)
    {
        Recheck(session);
        string[] entries = Directory.GetFileSystemEntries(session.WorkspaceRoot);
        if (entries.Length != 1 ||
            !string.Equals(Path.GetFileName(entries[0]), Marker, StringComparison.Ordinal))
            throw new InvalidOperationException("CWO0803: Session has outputs; cleanup refused.");
        File.Delete(entries[0]);
        Directory.Delete(session.WorkspaceRoot, recursive: false);
    }

    public static string RequireCanonicalDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("CWO0803: Workspace parent must be absolute.");
        string canonical = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!string.Equals(Path.TrimEndingDirectorySeparator(path), canonical,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !Directory.Exists(canonical))
            throw new InvalidOperationException("CWO0803: Existing canonical workspace parent required.");
        for (DirectoryInfo? part = new(canonical); part is not null; part = part.Parent)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("CWO0803: Workspace ancestor is a symlink.");
        return canonical;
    }

    private static byte[] CanonicalReceipt(HardwareBuildSession session) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            schema = Schema,
            session.SessionId,
            session.WorkspaceRoot,
            session.Toolchain,
            session.SourceInputsDigest,
            session.BindingsLockDigest,
            session.HardwareTargetDigest
        }));

    private static string Hash(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
