using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.Bindings.Resolution;

/// <summary>
/// Paths come from the Core-owned capture/manifest resolution, never from a receipt.
/// Source/RTL/tool bytes are read from disk on each evaluation; claim bytes are ignored.
/// The input paths may refer to read-only Golden files outside the build workspace.
/// </summary>
public sealed record BindingEvidenceFileSet(
    string PayloadFile, string SourceFile, string HwirFile, string RtlFile,
    string ToolFile, string ManifestFile, string LockFile, string TargetFile);

/// <summary>
/// Untrusted claimed metadata plus explicit Core-owned file locations. This is not a receipt.
/// The authority verifier must separately validate a signature over the precise scope.
/// </summary>
public sealed record BindingEvidenceArtifactRegistration(
    IndependentBindingEvidence Claim, BindingEvidenceFileSet Files);

public sealed record BindingEvidenceSnapshotReplay(
    string Workspace, string InputDagDigest, bool ByteIdentical);

/// <summary>
/// Bounded, read-only P02 artifact reader. Never executes a process, writes Golden
/// sources or interprets "PASS" text as evidence. Callers must inject a separate
/// independent authority verifier into HardwareBindingEvidenceGate.
/// </summary>
public sealed class FileSystemBindingEvidenceArtifactReader : IBindingEvidenceArtifactReader
{
    private readonly IReadOnlyDictionary<string, BindingEvidenceArtifactRegistration> registrations;
    private const int SnapshotLimit = 4 * 1024 * 1024;

    public FileSystemBindingEvidenceArtifactReader(
        IReadOnlyDictionary<string, BindingEvidenceArtifactRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        if (registrations.Count is 0 or > 32 ||
            registrations.Any(kv => string.IsNullOrWhiteSpace(kv.Key) ||
                kv.Value?.Claim is null || kv.Value.Files is null ||
                kv.Key != kv.Value.Claim.EvidenceId))
            throw new ArgumentException("Invalid evidence registration.", nameof(registrations));
        this.registrations = registrations.ToDictionary(x => x.Key,
            x => x.Value with
            {
                Claim = x.Value.Claim with
                {
                    Payload = ReadOnlyMemory<byte>.Empty,
                    DeterministicInputs = Array.AsReadOnly(
                        x.Value.Claim.DeterministicInputs.ToArray())
                }
            }, StringComparer.Ordinal);
    }

    public IndependentBindingEvidence? Read(HwEvidenceReference reference)
    {
        if (reference is null || !registrations.TryGetValue(reference.EvidenceId, out BindingEvidenceArtifactRegistration? entry))
            return null;

        BindingEvidenceFileSet f = entry.Files;
        if (Path.GetFileName(f.PayloadFile) != reference.Digest ||
            Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(f.PayloadFile))) != "sha256")
            throw new IOException("Evidence must be read from a content-addressed sha256 directory.");

        byte[] payload = ReadPinnedBytes(f.PayloadFile, 8 * 1024 * 1024);
        byte[] source = ReadPinnedBytes(f.SourceFile, SnapshotLimit);
        byte[] hwir = ReadPinnedBytes(f.HwirFile, 32 * 1024 * 1024);
        byte[] rtl = ReadPinnedBytes(f.RtlFile, 32 * 1024 * 1024);
        byte[] tool = ReadPinnedBytes(f.ToolFile, 256 * 1024 * 1024);
        byte[] manifest = ReadPinnedBytes(f.ManifestFile, SnapshotLimit);
        byte[] bindingLock = ReadPinnedBytes(f.LockFile, SnapshotLimit);
        byte[] target = ReadPinnedBytes(f.TargetFile, SnapshotLimit);

        // Target bytes are part of the exact replay, not an unchecked name in a receipt.
        if (!target.AsSpan().SequenceEqual(
                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry.Claim.Target))))
            throw new IOException("Pinned target snapshot bytes do not match the declared target.");

        return entry.Claim with
        {
            PayloadPath = "evidence/sha256/" + reference.Digest,
            Payload = payload,
            SourceFile = Artifact(source),
            HwirArtifact = Artifact(hwir),
            RtlArtifact = Artifact(rtl),
            ToolBinary = Artifact(tool),
            CanonicalManifestBytes = manifest,
            CanonicalLockBytes = bindingLock
        };
    }

    /// <summary>
    /// Read-only parent capture is copied into a NEW empty owned directory; every byte
    /// is rehashed at the destination and the original parents are read again.
    /// This is a byte-for-byte evidence snapshot replay, NOT a native-tool rerun
    /// and never by itself an independent proof or acceptance decision.
    /// </summary>
    public BindingEvidenceSnapshotReplay ReplaySnapshot(
        HwEvidenceReference reference, string newOwnedWorkspace)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newOwnedWorkspace);
        string root = Path.GetFullPath(newOwnedWorkspace);
        if (!registrations.TryGetValue(reference.EvidenceId, out BindingEvidenceArtifactRegistration? entry))
            throw new IOException("Replay evidence is not registered.");
        string sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(entry.Files.SourceFile))!;
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (root.Equals(sourceDirectory, comparison) ||
            root.StartsWith(Path.TrimEndingDirectorySeparator(sourceDirectory) +
                Path.DirectorySeparatorChar, comparison))
            throw new IOException("Replay must never write into the pinned source tree.");
        if (Directory.Exists(root) || File.Exists(root))
            throw new IOException("Replay must use a new empty owned workspace.");
        for (string? parent = Path.GetDirectoryName(root); parent is not null;
             parent = Path.GetDirectoryName(parent))
            if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Symlinked replay workspace ancestor refused.");
        IndependentBindingEvidence original = Read(reference) ??
            throw new IOException("Missing original pinned evidence.");
        Directory.CreateDirectory(Path.Combine(root, "evidence", "sha256"));
        string payload = Path.Combine(root, "evidence", "sha256", reference.Digest);
        string[] names = ["source.bin", "hwir.bin", "rtl.bin", "tool.bin",
            "manifest.json", "lock.json", "target.json"];
        string[] parentFiles = [entry.Files.SourceFile, entry.Files.HwirFile,
            entry.Files.RtlFile, entry.Files.ToolFile, entry.Files.ManifestFile,
            entry.Files.LockFile, entry.Files.TargetFile];
        string[] outputFiles = names.Select(name => Path.Combine(root, name)).ToArray();

        try
        {
            WriteNew(payload, original.Payload.Span);
            for (int i = 0; i < names.Length; i++)
                WriteNew(outputFiles[i], ReadPinnedBytes(parentFiles[i],
                    i == 3 ? 256 * 1024 * 1024 :
                    i is 1 or 2 ? 32 * 1024 * 1024 : SnapshotLimit));

            BindingEvidenceFileSet replayPaths = new BindingEvidenceFileSet(payload, outputFiles[0],
                outputFiles[1], outputFiles[2], outputFiles[3], outputFiles[4],
                outputFiles[5], outputFiles[6]);
            FileSystemBindingEvidenceArtifactReader replayReader = new FileSystemBindingEvidenceArtifactReader(
                new Dictionary<string, BindingEvidenceArtifactRegistration>
                {
                    [reference.EvidenceId] = entry with { Files = replayPaths }
                });
            IndependentBindingEvidence replay = replayReader.Read(reference) ??
                throw new IOException("Replay evidence missing.");
            IndependentBindingEvidence current = Read(reference) ??
                throw new IOException("Original evidence disappeared during replay.");
            string[] before = Fingerprints(original);
            string[] after = Fingerprints(replay);
            if (!before.SequenceEqual(after, StringComparer.Ordinal) ||
                !before.SequenceEqual(Fingerprints(current), StringComparer.Ordinal))
                throw new IOException("Parent evidence drifted during immutable snapshot replay.");

            string dag = string.Concat(names.Prepend("payload").Zip(before,
                (name, digest) => name + "\0" + digest + "\n"));
            return new BindingEvidenceSnapshotReplay(root,
                BindingResolutionDigests.Sha256(Encoding.UTF8.GetBytes(dag)), true);
        }
        catch
        {
            // Never claim replay succeeded on a partial filesystem copy.
            throw;
        }
    }

    private static string[] Fingerprints(IndependentBindingEvidence e) =>
    [
        BindingResolutionDigests.Sha256(e.Payload.Span),
        e.SourceFile.Sha256, e.HwirArtifact.Sha256, e.RtlArtifact.Sha256,
        e.ToolBinary.Sha256,
        BindingResolutionDigests.Sha256(e.CanonicalManifestBytes.Span),
        BindingResolutionDigests.Sha256(e.CanonicalLockBytes.Span),
        BindingResolutionDigests.Sha256(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e.Target)))
    ];

    private static VerifiedBindingArtifact Artifact(byte[] bytes) =>
        new(BindingResolutionDigests.Sha256(bytes), bytes);

    private static void WriteNew(string path, ReadOnlySpan<byte> bytes)
    {
        using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 8192, FileOptions.WriteThrough);
        file.Write(bytes);
        file.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Refuses symlinks in any existing ancestor, streams with a hard size cap,
    /// and rechecks the same file after reading to catch ordinary concurrent drift.
    /// An OS-level immutable/open-by-handle snapshot requires CW-INT-14 isolation.
    /// </summary>
    public static byte[] ReadPinnedBytes(string path, int maxBytes,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new IOException("Evidence file path must be absolute and explicitly pinned.");
        string full = Path.GetFullPath(path);
        for (string? current = full; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked evidence input or directory refused.");
        }

        byte[] ReadOnce()
        {
            using FileStream stream = new(full, FileMode.Open, FileAccess.Read,
                FileShare.Read, 8192, FileOptions.SequentialScan);
            if (stream.Length <= 0 || stream.Length > maxBytes)
                throw new IOException("Evidence input size exceeds bounded limit.");
            using MemoryStream data = new();
            byte[] buffer = new byte[8192];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = stream.Read(buffer, 0, buffer.Length);
                if (count == 0) break;
                if (data.Length + count > maxBytes)
                    throw new IOException("Evidence file grew during bounded read.");
                data.Write(buffer, 0, count);
            }
            if (data.Length != stream.Length)
                throw new IOException("Evidence file length changed while reading.");
            return data.ToArray();
        }

        byte[] first = ReadOnce();
        byte[] second = ReadOnce();
        cancellationToken.ThrowIfCancellationRequested();
        if (!first.AsSpan().SequenceEqual(second))
            throw new IOException("Evidence file bytes changed during read.");
        return first;
    }
}
