using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Orchestration;

/// <summary>Bounded immutable content store for a complete compiler stage graph and its payload.</summary>
public sealed class CompilerStageStore
{
    private const int MaximumEntryBytes = 64 * 1024 * 1024;
    private const int MaximumEntries = 1024;
    // At most one private, canonical manifest per store. Never cache ownership,
    // file metadata, caller-provided arrays or decoded mutable payloads.
    private const int MaximumCachedBytes = 4 * 1024 * 1024;
    private sealed record VerifiedManifest(string Address, byte[] Bytes);
    private VerifiedManifest? lastVerified;
    private const string Schema = "circuitweave.compiler-stage-manifest/v1";
    private sealed record Entry(string Schema, CompilerStageGraph Graph, string PayloadSha256, byte[] Payload);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Require current project ownership even on local cache hits.
    /// A digest alone establishes content identity, not a retained lease.</summary>
    public bool RequireRetainedOwnership { get; init; }

    /// <summary>Host authority must renew the current run or throw. Without a live
    /// lease the compiler can validate ancestors but must regenerate terminal output.</summary>
    public Action<CancellationToken>? RenewRunLease { get; init; }

    internal object InstanceIdentity { get; } = new();
    private readonly string directory;

    private readonly Action<CompilerStageGraph, byte[], CancellationToken>? commitRetained;

    private readonly Func<string, CancellationToken, byte[]?>? openRetained;

    public CompilerStageStore(string directory) : this(directory, null) { }

    public CompilerStageStore(string directory,
        Action<CompilerStageGraph, byte[], CancellationToken>? commitRetained,
        Func<string, CancellationToken, byte[]?>? openRetained = null)
    {
        if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
            throw new InvalidDataException("An existing absolute compiler stage directory is required.");
        this.directory = Path.GetFullPath(directory);
        this.commitRetained = commitRetained;
        this.openRetained = openRetained;
        for (var parent = new DirectoryInfo(this.directory); parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked compiler stage directories are forbidden.");
    }

    // Discovery requires an authoritative workspace index. A locally supplied file name
    // alone cannot authorize reuse of an unpinned semantic payload.
    public Func<CancellationToken, IEnumerable<string>>? WorkspaceCheckpoints { private get; init; }

    /// <summary>Authoritative intersection of checkpoint roots by exact ancestor artifacts.</summary>
    public Func<CompilerStageGraph, CancellationToken, IEnumerable<string>>? FindWorkspaceCheckpoints { private get; init; }
    internal bool HasPrefixIndex => FindWorkspaceCheckpoints is not null;

    private long opens, indexedQueries, readBytes, writes, writtenBytes, validatedEntries, retainedReads, discoveredEntries,
        discoveryBytes, prefixMisses, readTicks, validationTicks;
    public CompilerStageStoreMetrics Metrics => new(Interlocked.Read(ref opens), Interlocked.Read(ref readBytes),
        Interlocked.Read(ref writes), Interlocked.Read(ref writtenBytes), Interlocked.Read(ref validatedEntries))
        { IndexedQueries = Interlocked.Read(ref indexedQueries), RetainedReads = Interlocked.Read(ref retainedReads),
            DiscoveredEntries = Interlocked.Read(ref discoveredEntries), DiscoveryPayloadBytes = Interlocked.Read(ref discoveryBytes),
            PrefixMisses = Interlocked.Read(ref prefixMisses), ReadTicks = Interlocked.Read(ref readTicks),
            ValidationTicks = Interlocked.Read(ref validationTicks) };

    internal IEnumerable<(string Address, CompilerStageGraph Graph, byte[] Payload)> Discover(
        CompilerStageGraph prefix, CompilerStep terminal, CancellationToken token,
        (string Address, CompilerStageGraph Graph, byte[] Payload)? opened = null)
    {
        if (WorkspaceCheckpoints is null && FindWorkspaceCheckpoints is null) yield break;
        prefix.Validate();
        token.ThrowIfCancellationRequested();
        if (HasPrefixIndex) Interlocked.Increment(ref indexedQueries);
        var pins = FindWorkspaceCheckpoints is { } find ? find(prefix, token) : WorkspaceCheckpoints!(token);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        long bytes = 0;
        foreach (string pin in pins)
        {
            token.ThrowIfCancellationRequested();
            if (++count > MaximumEntries)
                throw new InvalidDataException("Workspace checkpoint discovery budget exceeded.");
            if (!seen.Add(pin)) throw new InvalidDataException("Duplicate workspace checkpoint.");
            (CompilerStageGraph Graph, byte[] Payload) entry;
            if (opened is { } prior && prior.Address == pin)
            {
                if (RequireRetainedOwnership) RecheckAddress(pin, token);
                entry = (prior.Graph, prior.Payload);
            }
            else entry = Open(pin, token);
            Interlocked.Increment(ref discoveredEntries);
            bytes += entry.Payload.Length;
            Interlocked.Add(ref discoveryBytes, entry.Payload.Length);
            if (bytes > 1024L * 1024 * 1024)
                throw new InvalidDataException("Workspace checkpoint discovery byte budget exceeded.");
            var keys = entry.Graph.Keys;
            bool matches = keys.Length >= prefix.Keys.Length && prefix.Keys.Select((key, i) =>
                key.Step == keys[i].Step && key.Digest == keys[i].Digest &&
                key.Dependencies.SequenceEqual(keys[i].Dependencies)).All(match => match);
            if (!matches && HasPrefixIndex)
                throw new InvalidDataException("Indexed checkpoint differs from the requested compiler stage prefix.");
            if (!matches) Interlocked.Increment(ref prefixMisses);
            if (matches && keys[^1].Step <= terminal)
                yield return (pin, entry.Graph, entry.Payload);
        }
    }


    private string Location(string digest)
    {
        if (digest is not { Length: 64 } || !digest.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Expected a canonical manifest digest.");
        return Path.Combine(directory, digest + ".cw-stage");
    }

    internal string Retain(CompilerStageGraph graph, byte[] payload, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(payload);
        token.ThrowIfCancellationRequested();
        if (RequireRetainedOwnership && (commitRetained is null || openRetained is null))
            throw new InvalidDataException("The retained workspace requires both publication and ownership callbacks.");
        graph.Validate();
        if (payload.Length > MaximumEntryBytes * 3 / 4)
            throw new InvalidDataException("Compiler stage payload exceeds its byte budget.");
        string payloadDigest = Convert.ToHexStringLower(HashBytes(payload, token));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry(Schema, graph, payloadDigest, payload), Options);
        if (bytes.Length > MaximumEntryBytes)
            throw new InvalidDataException("Compiler stage entry exceeds its byte budget.");
        string digest = Convert.ToHexStringLower(HashBytes(bytes, token));
        string path = Location(digest);
        using var gate = LockStore(token);
        token.ThrowIfCancellationRequested();
        if (File.Exists(path))
        {
            byte[] existing = Read(path, token);
            if (!bytes.AsSpan().SequenceEqual(existing))
            {
                // A failed cache read may already have been recovered by Open. Only
                // reuse the address when the authority still owns these exact bytes.
                token.ThrowIfCancellationRequested();
                if (openRetained?.Invoke(digest, token) is not { } retained ||
                    !bytes.AsSpan().SequenceEqual(retained))
                    throw new InvalidDataException("Conflicting immutable compiler stage entry.");
                Interlocked.Increment(ref retainedReads);
                token.ThrowIfCancellationRequested();
            }
            PublishRetained(graph, bytes, digest, token);
            return digest;
        }
        long remaining = 1024L * 1024 * 1024 - bytes.Length;
        int count = 0;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.cw-stage"))
        {
            token.ThrowIfCancellationRequested();
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked compiler stage entry.");
            if (++count >= MaximumEntries || file.Length > remaining)
                throw new InvalidOperationException("Compiler stage store entry budget exhausted.");
            remaining -= file.Length;
        }
        string pending = Path.Combine(directory, ".cw-stage.pending");
        bool owned = false;
        try
        {
            if (File.Exists(pending))
            {
                if (File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("Linked compiler stage pending entry.");
                File.Delete(pending);
            }
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                for (int offset = 0; offset < bytes.Length; offset += 65536)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(bytes, offset, Math.Min(65536, bytes.Length - offset));
                }
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            // A retained checkpoint becomes authoritative before the local cache entry is visible.
            PublishRetained(graph, bytes, digest, token);
            File.Move(pending, path, overwrite: false);
            owned = false;
            Interlocked.Increment(ref writes);
            Interlocked.Add(ref writtenBytes, bytes.Length);
        }
        finally
        {
            if (owned && File.Exists(pending))
            {
                if (File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("Linked compiler stage pending entry.");
                File.Delete(pending);
            }
        }
        return digest;
    }

    private void PublishRetained(CompilerStageGraph graph, byte[] bytes, string digest, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        commitRetained?.Invoke(graph, bytes, token);
        if (!RequireRetainedOwnership) return;
        // A successful submission alone does not establish that the current
        // workspace can open the exact root. Never expose a local cache entry
        // as a retained checkpoint without an authoritative read-back.
        token.ThrowIfCancellationRequested();
        var retained = openRetained?.Invoke(digest, token);
        if (retained is null || !bytes.AsSpan().SequenceEqual(retained))
            throw new InvalidDataException("Workspace did not retain the exact compiler stage manifest.");
        Interlocked.Increment(ref retainedReads);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Evict only local cache entries whose retained copy is readable and byte-identical.</summary>
    public void CollectRetainedCopies(Func<string, Action<byte[]>, CancellationToken, bool> withRetained,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(withRetained);

        using var gate = LockStore(token);
        var copies = new List<FileInfo>();
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.cw-stage"))
        {
            token.ThrowIfCancellationRequested();
            if (copies.Count == MaximumEntries)
                throw new InvalidDataException("Compiler stage collection exceeds the entry budget.");
            copies.Add(file);
        }
        foreach (var file in copies)
        {
            token.ThrowIfCancellationRequested();
            string digest = Path.GetFileNameWithoutExtension(file.Name);
            if (!CompilerStageGraph.Digest(digest)) continue;
            int ownerThread = Environment.CurrentManagedThreadId;
            bool active = true;
            bool invoked = false;
            try
            {
                withRetained(digest, retained =>
                {
                    if (Environment.CurrentManagedThreadId != ownerThread || !active || invoked)
                        throw new InvalidOperationException("Retained callback must run once synchronously.");
                    invoked = true;
                    if (retained is not { Length: > 0 and <= MaximumEntryBytes })
                        throw new InvalidDataException("Retained checkpoint exceeds the stage entry budget.");
                    byte[] local = Read(file.FullName, token);
                    if (Convert.ToHexStringLower(HashBytes(retained, token)) != digest ||
                        !retained.AsSpan().SequenceEqual(local))
                        throw new InvalidDataException("Local checkpoint does not match its retained copy.");
                    token.ThrowIfCancellationRequested();
                    File.Delete(file.FullName);
                }, token);
            }
            finally { active = false; }
        }
    }

    private FileStream LockStore(CancellationToken token) =>
        AcquireWriter(Path.Combine(directory, ".cw-stage.lock"), token);

    internal static FileStream AcquireWriter(string path, CancellationToken token)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (new FileInfo(path).LinkTarget is not null ||
                File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked compiler stage lock.");
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (((ex.HResult & 0xffff) is 32 or 33 ||
                OperatingSystem.IsLinux() && (ex.HResult & 0xffff) == 11) &&
                System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(10))
            {
                if (token.WaitHandle.WaitOne(25)) token.ThrowIfCancellationRequested();
            }
        }
    }

    private byte[] ReadVerifiedManifest(string manifestSha256, CancellationToken token,
        out long validationStart, out long hashTicks)
    {
        string path = Location(manifestSha256);
        long readStart = System.Diagnostics.Stopwatch.GetTimestamp();
        byte[]? bytes = null;
        try { bytes = Read(path, token); }
        catch (FileNotFoundException) when (openRetained is not null) { }
        long localBytes = bytes?.Length ?? 0;
        var address = Convert.FromHexString(manifestSha256);
        long readEnd = System.Diagnostics.Stopwatch.GetTimestamp();
        var known = Volatile.Read(ref lastVerified);
        bool Exact(byte[] current) => known is not null && known.Address == manifestSha256 &&
            known.Bytes.AsSpan().SequenceEqual(current);
        bool validAddress = bytes is not null && (Exact(bytes) ||
            CryptographicOperations.FixedTimeEquals(HashBytes(bytes, token), address));
        validationStart = System.Diagnostics.Stopwatch.GetTimestamp();
        hashTicks = validationStart - readEnd;
        if (!validAddress || RequireRetainedOwnership)
        {
            // Recover only from the same authoritative address. Leave a conflicting
            // local file untouched and never fall back on link or size violations.
            token.ThrowIfCancellationRequested();
            var retained = openRetained?.Invoke(manifestSha256, token);
            if (retained is null)
            {
                token.ThrowIfCancellationRequested();
                if (RequireRetainedOwnership)
                    throw new InvalidDataException("Checkpoint is not retained by the current workspace project.");
                if (bytes is null)
                    throw new FileNotFoundException("Checkpoint is unavailable in the local store and retained project.", path);
                throw new InvalidDataException("Compiler stage manifest address mismatch.");
            }
            if (retained.Length is < 1 or > MaximumEntryBytes)
                throw new InvalidDataException("Retained checkpoint exceeds the stage entry budget.");
            token.ThrowIfCancellationRequested();
            if (validAddress)
            {
                if (!retained.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Workspace checkpoint differs from the local manifest.");
            }
            else bytes = Exact(retained) ? known!.Bytes : (byte[])retained.Clone();
            Interlocked.Increment(ref retainedReads);
            Interlocked.Add(ref readBytes, retained.Length);
            validationStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!validAddress && !ReferenceEquals(bytes, known?.Bytes) &&
                !CryptographicOperations.FixedTimeEquals(HashBytes(bytes!, token), address))
                throw new InvalidDataException("Retained compiler stage manifest address mismatch.");
        }
        Interlocked.Increment(ref opens);
        Interlocked.Add(ref readBytes, localBytes);
        Interlocked.Add(ref readTicks, validationStart - readStart - hashTicks);
        token.ThrowIfCancellationRequested();
        return bytes!;
    }

    // Only for a privately decoded checkpoint from this store and this exact
    // address. Recheck current ownership and bytes on every borrowed lease.
    internal void RecheckAddress(string manifestSha256, CancellationToken token)
    {
        _ = ReadVerifiedManifest(manifestSha256, token, out long start, out long hashTicks);
        Interlocked.Add(ref validationTicks, hashTicks + System.Diagnostics.Stopwatch.GetTimestamp() - start);
    }

    internal (CompilerStageGraph Graph, byte[] Payload) Open(string manifestSha256, CancellationToken token)
    {
        var bytes = ReadVerifiedManifest(manifestSha256, token, out long validationStart, out long hashTicks);
        var entry = JsonSerializer.Deserialize<Entry>(bytes, Options);
        token.ThrowIfCancellationRequested();
        if (entry is not { Schema: Schema, Graph.Keys.IsDefaultOrEmpty: false } || entry.Payload is null ||
            !StringComparer.Ordinal.Equals(entry.PayloadSha256,
                Convert.ToHexStringLower(HashBytes(entry.Payload, token))) ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(entry, Options)))
            throw new InvalidDataException("Invalid compiler stage manifest or payload.");
        entry.Graph.Validate();
        token.ThrowIfCancellationRequested();
        if (RequireRetainedOwnership && bytes.Length <= MaximumCachedBytes)
            Volatile.Write(ref lastVerified, new VerifiedManifest(manifestSha256, bytes));
        Interlocked.Increment(ref validatedEntries);
        Interlocked.Add(ref validationTicks, hashTicks + System.Diagnostics.Stopwatch.GetTimestamp() - validationStart);
        return (entry.Graph, entry.Payload);
    }

    private static byte[] HashBytes(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const int block = 1024 * 1024;
        if (!token.CanBeCanceled || bytes.Length <= block) return SHA256.HashData(bytes);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            int length = Math.Min(block, bytes.Length);
            hash.AppendData(bytes[..length]);
            token.ThrowIfCancellationRequested();
            bytes = bytes[length..];
        }
        return hash.GetHashAndReset();
    }

    private static byte[] Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked compiler stage entry.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > MaximumEntryBytes)
            throw new InvalidDataException("Compiler stage entry is outside its byte budget.");
        byte[] bytes = new byte[(int)input.Length];
        for (int offset = 0; offset < bytes.Length; offset += 65536)
        {
            token.ThrowIfCancellationRequested();
            input.ReadExactly(bytes.AsSpan(offset, Math.Min(65536, bytes.Length - offset)));
        }
        if (input.ReadByte() != -1) throw new InvalidDataException("Compiler stage entry changed during read.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }


}

public readonly record struct CompilerStageStoreMetrics(long ManifestOpens, long ManifestBytesRead,
    long LocalWrites, long LocalBytesWritten, long IntegrityValidations)
{
    public long IndexedQueries { get; init; }
    public long RetainedReads { get; init; }
    public long DiscoveredEntries { get; init; }
    [JsonIgnore]
    public long DiscoveryPayloadBytes { get; init; }
    [JsonIgnore]
    public long PrefixMisses { get; init; }
    [JsonIgnore]
    public long ReadTicks { get; init; }
    [JsonIgnore]
    public long ValidationTicks { get; init; }
}
