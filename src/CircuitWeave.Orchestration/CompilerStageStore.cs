using System.Collections.Immutable;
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

    internal bool HasExternalRetention => commitRetained is not null || openRetained is not null;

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
        for (DirectoryInfo? parent = new DirectoryInfo(this.directory); parent is not null; parent = parent.Parent)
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
    private CompilerStageOperationMeasurement? latestOperation;
    private CompilerStageCollectionMeasurement? latestCollection;
    public CompilerStageStoreMetrics Metrics => new(Interlocked.Read(ref opens), Interlocked.Read(ref readBytes),
        Interlocked.Read(ref writes), Interlocked.Read(ref writtenBytes), Interlocked.Read(ref validatedEntries))
        { IndexedQueries = Interlocked.Read(ref indexedQueries), RetainedReads = Interlocked.Read(ref retainedReads),
            DiscoveredEntries = Interlocked.Read(ref discoveredEntries), DiscoveryPayloadBytes = Interlocked.Read(ref discoveryBytes),
            PrefixMisses = Interlocked.Read(ref prefixMisses), ReadTicks = Interlocked.Read(ref readTicks),
            ValidationTicks = Interlocked.Read(ref validationTicks),
            LatestOperation = Volatile.Read(ref latestOperation),
            LatestCollection = Volatile.Read(ref latestCollection) };

    internal IEnumerable<(string Address, CompilerStageGraph Graph, byte[] Payload)> Discover(
        CompilerStageGraph prefix, CompilerStep terminal, CancellationToken token,
        (string Address, CompilerStageGraph Graph, byte[] Payload)? opened = null)
    {
        if (WorkspaceCheckpoints is null && FindWorkspaceCheckpoints is null) yield break;
        prefix.Validate();
        token.ThrowIfCancellationRequested();
        if (HasPrefixIndex) Interlocked.Increment(ref indexedQueries);
        IEnumerable<string> pins = FindWorkspaceCheckpoints is { } find ? find(prefix, token) : WorkspaceCheckpoints!(token);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        long bytes = 0;
        token.ThrowIfCancellationRequested();
        using IEnumerator<string> enumerator = pins.GetEnumerator();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            bool hasNext = enumerator.MoveNext();
            token.ThrowIfCancellationRequested();
            if (!hasNext) yield break;

            string pin = enumerator.Current;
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
            ImmutableArray<CompilerStageKey> keys = entry.Graph.Keys;
            bool matches = keys.Length >= prefix.Keys.Length && prefix.Keys.Select((key, i) =>
                key.Step == keys[i].Step && key.Digest == keys[i].Digest &&
                key.Dependencies.SequenceEqual(keys[i].Dependencies)).All(match => match);
            if (!matches && HasPrefixIndex)
                throw new InvalidDataException("Indexed checkpoint differs from the requested compiler stage prefix.");
            if (!matches) Interlocked.Increment(ref prefixMisses);
            token.ThrowIfCancellationRequested();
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

    internal string Retain(CompilerStageGraph graph, byte[] payload, CancellationToken token,
        Action? beforeLocalCommit = null)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        long? lockTicks = null, writeTicks = null, retainedTicks = null;
        long bytesWritten = 0;
        string? address = null;
        CompilerStageOperationOutcome outcome = CompilerStageOperationOutcome.Failed;
        try
        {
            ArgumentNullException.ThrowIfNull(graph);
            ArgumentNullException.ThrowIfNull(payload);
            token.ThrowIfCancellationRequested();
            if (beforeLocalCommit is not null && (RequireRetainedOwnership || HasExternalRetention))
                throw new InvalidDataException("A local commit guard cannot authorize external retention.");
            if (RequireRetainedOwnership && (commitRetained is null || openRetained is null))
                throw new InvalidDataException("The retained workspace requires both publication and ownership callbacks.");
            graph.Validate();
            if (payload.Length > MaximumEntryBytes * 3 / 4)
                throw new InvalidDataException("Compiler stage payload exceeds its byte budget.");
            // Hash and encode a single owned snapshot of the caller's payload.
            byte[] ownedPayload = payload.ToArray();
            string payloadDigest = Convert.ToHexStringLower(HashBytes(ownedPayload, token));
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry(Schema, graph, payloadDigest, ownedPayload), Options);
            if (bytes.Length > MaximumEntryBytes)
                throw new InvalidDataException("Compiler stage entry exceeds its byte budget.");
            string digest = Convert.ToHexStringLower(HashBytes(bytes, token));
            address = digest;
            string path = Location(digest);
            FileStream gate;
            long phase = System.Diagnostics.Stopwatch.GetTimestamp();
            try { gate = LockStore(token); }
            finally { lockTicks = System.Diagnostics.Stopwatch.GetTimestamp() - phase; }
            using FileStream heldGate = gate;
            token.ThrowIfCancellationRequested();
            byte[]? existing = null;
            try { existing = Read(path, token); }
            catch (FileNotFoundException)
            {
                token.ThrowIfCancellationRequested();
            }
            if (existing is not null)
            {
                if (!bytes.AsSpan().SequenceEqual(existing))
                {
                    // A failed cache read may already have been recovered by Open. Only
                    // reuse the address when the authority still owns these exact bytes.
                    token.ThrowIfCancellationRequested();
                    byte[]? retained = openRetained?.Invoke(digest, token);
                    token.ThrowIfCancellationRequested();
                    if (retained is null || !bytes.AsSpan().SequenceEqual(retained))
                        throw new InvalidDataException("Conflicting immutable compiler stage entry.");
                    Interlocked.Increment(ref retainedReads);
                }
                phase = System.Diagnostics.Stopwatch.GetTimestamp();
                beforeLocalCommit?.Invoke();
                try { PublishRetained(graph, bytes, digest, token); }
                finally { if (commitRetained is not null) retainedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - phase; }
                outcome = CompilerStageOperationOutcome.Completed;
                return digest;
            }
            long remaining = 1024L * 1024 * 1024 - bytes.Length;
            int count = 0;
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*.cw-stage"))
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
            bool failed = false;
            try
            {
                if (File.Exists(pending))
                {
                    if (File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
                        throw new InvalidDataException("Linked compiler stage pending entry.");
                    File.Delete(pending);
                }
                phase = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    using FileStream output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    owned = true;
                    for (int offset = 0; offset < bytes.Length; offset += 65536)
                    {
                        token.ThrowIfCancellationRequested();
                        int countBytes = Math.Min(65536, bytes.Length - offset);
                        output.Write(bytes, offset, countBytes);
                        bytesWritten += countBytes;
                    }
                    output.Flush(true);
                }
                finally { writeTicks = System.Diagnostics.Stopwatch.GetTimestamp() - phase; }
                token.ThrowIfCancellationRequested();
                // A retained checkpoint becomes authoritative before the local cache entry is visible.
                phase = System.Diagnostics.Stopwatch.GetTimestamp();
                try { PublishRetained(graph, bytes, digest, token); }
                finally { if (commitRetained is not null) retainedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - phase; }
                try
                {
                    if (beforeLocalCommit is not null)
                    {
                        token.ThrowIfCancellationRequested();
                        beforeLocalCommit();
                    }
                    File.Move(pending, path, overwrite: false);
                    owned = false;
                    Interlocked.Increment(ref writes);
                    Interlocked.Add(ref writtenBytes, bytes.Length);
                }
                catch (IOException) when (RequireRetainedOwnership)
                {
                    // The authority already read back these bytes. A local rename
                    // error can be resolved by the immutable address, without
                    // repeating either the authority write or the rename.
                    if (!bytes.AsSpan().SequenceEqual(Read(path, token)))
                        throw;
                }
            }
            catch
            {
                failed = true;
                throw;
            }
            finally
            {
                try
                {
                    if (owned && File.Exists(pending))
                    {
                        if (File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
                            throw new InvalidDataException("Linked compiler stage pending entry.");
                        File.Delete(pending);
                    }
                }
                catch (Exception error) when (failed && error is
                    (IOException or UnauthorizedAccessException or InvalidDataException))
                {
                    // Cleanup must not replace the authority's original outcome.
                }
            }
            outcome = CompilerStageOperationOutcome.Completed;
            return digest;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = CompilerStageOperationOutcome.Canceled;
            throw;
        }
        finally
        {
            if (address is not null)
                Volatile.Write(ref latestOperation, new CompilerStageOperationMeasurement(address,
                    CompilerStageOperationKind.Retain, outcome,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started), null, null, null, null)
                {
                    LockWait = lockTicks is { } wait ? System.Diagnostics.Stopwatch.GetElapsedTime(0, wait) : null,
                    LocalWrite = writeTicks is { } write ? System.Diagnostics.Stopwatch.GetElapsedTime(0, write) : null,
                    RetainedPublication = retainedTicks is { } retain ? System.Diagnostics.Stopwatch.GetElapsedTime(0, retain) : null,
                    BytesWritten = bytesWritten
                });
        }
    }

    private void PublishRetained(CompilerStageGraph graph, byte[] bytes, string digest, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        commitRetained?.Invoke(graph, bytes.ToArray(), token);
        if (!RequireRetainedOwnership) return;
        // A successful submission alone does not establish that the current
        // workspace can open the exact root. Never expose a local cache entry
        // as a retained checkpoint without an authoritative read-back.
        token.ThrowIfCancellationRequested();
        byte[]? retained = openRetained?.Invoke(digest, token);
        token.ThrowIfCancellationRequested();
        if (retained is null || !bytes.AsSpan().SequenceEqual(retained))
            throw new InvalidDataException("Workspace did not retain the exact compiler stage manifest.");
        Interlocked.Increment(ref retainedReads);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Evict only local cache entries whose retained copy is readable and byte-identical.</summary>
    /// <param name="withRetained">Invokes the callback once, synchronously, under
    /// authoritative ownership of the exact checkpoint. Returns false only if no
    /// callback was invoked. The callback completes the eviction under that ownership.</param>
    /// <param name="token">Cancellation token for the collection.</param>
    public void CollectRetainedCopies(Func<string, Action<byte[]>, CancellationToken, bool> withRetained,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(withRetained);

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        TimeSpan lockWait = default;
        long queried = 0, examined = 0, examinedBytes = 0, removed = 0, removedBytes = 0;
        CompilerStageOperationOutcome outcome = CompilerStageOperationOutcome.Failed;
        try
        {
            FileStream gate;
            try
            {
                gate = LockStore(token);
            }
            finally { lockWait = System.Diagnostics.Stopwatch.GetElapsedTime(start); }

            using (gate)
            {
                List<FileInfo> copies = new List<FileInfo>();
                foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*.cw-stage"))
                {
                    token.ThrowIfCancellationRequested();
                    if (copies.Count == MaximumEntries)
                        throw new InvalidDataException("Compiler stage collection exceeds the entry budget.");
                    copies.Add(file);
                }
                foreach (FileInfo file in copies)
                {
                    token.ThrowIfCancellationRequested();
                    string digest = Path.GetFileNameWithoutExtension(file.Name);
                    if (!CompilerStageGraph.Digest(digest)) continue;
                    int ownerThread = Environment.CurrentManagedThreadId;
                    bool active = true;
                    bool invoked = false;
                    bool completed = false;
                    int invalidInvocation = 0;
                    try
                    {
                        queried++;
                        bool owned = withRetained(digest, retained =>
                        {
                            if (Environment.CurrentManagedThreadId != ownerThread || !active || invoked)
                            {
                                Interlocked.Exchange(ref invalidInvocation, 1);
                                throw new InvalidOperationException("Retained callback must run once synchronously.");
                            }
                            invoked = true;
                            Evict(retained);
                            completed = true;
                        }, token);
                        token.ThrowIfCancellationRequested();
                        // A provider can catch a callback exception and still report ownership.
                        if (Volatile.Read(ref invalidInvocation) != 0 || owned != invoked || invoked != completed)
                            throw new InvalidDataException("Retained ownership requires one successful synchronous callback.");

                        void Evict(byte[] retained)
                        {
                            token.ThrowIfCancellationRequested();
                            if (retained is not { Length: > 0 and <= MaximumEntryBytes })
                                throw new InvalidDataException("Retained checkpoint exceeds the stage entry budget.");
                            byte[] local;
                            try { local = Read(file.FullName, token); }
                            catch (FileNotFoundException)
                            {
                                token.ThrowIfCancellationRequested();
                                return; // A concurrent collector already removed the local copy.
                            }
                            examined++;
                            examinedBytes += local.LongLength;
                            if (Convert.ToHexStringLower(HashBytes(retained, token)) != digest ||
                                !retained.AsSpan().SequenceEqual(local))
                                throw new InvalidDataException("Local checkpoint does not match its retained copy.");
                            token.ThrowIfCancellationRequested();
                            try { File.Delete(file.FullName); }
                            catch (IOException error) when (OperatingSystem.IsWindows() &&
                                error.HResult == unchecked((int)0x80070020))
                            {
                                // An open local reader can prevent deletion on Windows.
                                token.ThrowIfCancellationRequested();
                                return;
                            }
                            removed++;
                            removedBytes += local.LongLength;
                        }
                    }
                    finally { active = false; }
                }
            }
            token.ThrowIfCancellationRequested();
            outcome = CompilerStageOperationOutcome.Completed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = CompilerStageOperationOutcome.Canceled;
            throw;
        }
        finally
        {
            Volatile.Write(ref latestCollection, new CompilerStageCollectionMeasurement(outcome,
                System.Diagnostics.Stopwatch.GetElapsedTime(start), lockWait, queried, examined, examinedBytes, removed, removedBytes));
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
        out long validationStart, out long addressValidationTicks, out long localBytes, out long retainedBytes, out long readDurationTicks)
    {
        string path = Location(manifestSha256);
        long readStart = System.Diagnostics.Stopwatch.GetTimestamp();
        byte[]? bytes = null;
        try { bytes = Read(path, token); }
        catch (IOException error) when (openRetained is not null &&
            error is FileNotFoundException or DirectoryNotFoundException) { }
        long readEnd = System.Diagnostics.Stopwatch.GetTimestamp();
        readDurationTicks = readEnd - readStart;
        localBytes = bytes?.Length ?? 0;
        retainedBytes = 0;
        byte[] address = Convert.FromHexString(manifestSha256);
        VerifiedManifest? known = Volatile.Read(ref lastVerified);
        bool Exact(byte[] current) => known is not null && known.Address == manifestSha256 &&
            known.Bytes.AsSpan().SequenceEqual(current);
        bool validAddress = bytes is not null && (Exact(bytes) ||
            CryptographicOperations.FixedTimeEquals(HashBytes(bytes, token), address));
        validationStart = System.Diagnostics.Stopwatch.GetTimestamp();
        addressValidationTicks = validationStart - readEnd;
        if (!validAddress || RequireRetainedOwnership)
        {
            // Recover only from the same authoritative address. Leave a conflicting
            // local file untouched and never fall back on link or size violations.
            token.ThrowIfCancellationRequested();
            long retainedReadStart = System.Diagnostics.Stopwatch.GetTimestamp();
            byte[]? retained = openRetained?.Invoke(manifestSha256, token);
            long retainedReadEnd = System.Diagnostics.Stopwatch.GetTimestamp();
            token.ThrowIfCancellationRequested();
            if (openRetained is not null)
                readDurationTicks += retainedReadEnd - retainedReadStart;
            if (retained is null)
            {
                if (RequireRetainedOwnership)
                    throw new InvalidDataException("Checkpoint is not retained by the current workspace project.");
                if (bytes is null)
                    throw new FileNotFoundException("Checkpoint is unavailable in the local store and retained project.", path);
                throw new InvalidDataException("Compiler stage manifest address mismatch.");
            }
            if (retained.Length is < 1 or > MaximumEntryBytes)
                throw new InvalidDataException("Retained checkpoint exceeds the stage entry budget.");
            retainedBytes = retained.Length;
            if (validAddress)
            {
                if (!retained.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Workspace checkpoint differs from the local manifest.");
            }
            else bytes = Exact(retained) ? known!.Bytes : (byte[])retained.Clone();
            Interlocked.Increment(ref retainedReads);
            Interlocked.Add(ref readBytes, retained.Length);
            validationStart = System.Diagnostics.Stopwatch.GetTimestamp();
            // Equality, cache comparison and copying are local integrity work.
            addressValidationTicks += validationStart - retainedReadEnd;
            if (!validAddress && !ReferenceEquals(bytes, known?.Bytes) &&
                !CryptographicOperations.FixedTimeEquals(HashBytes(bytes!, token), address))
                throw new InvalidDataException("Retained compiler stage manifest address mismatch.");
        }
        Interlocked.Increment(ref opens);
        Interlocked.Add(ref readBytes, localBytes);
        Interlocked.Add(ref readTicks, readDurationTicks);
        token.ThrowIfCancellationRequested();
        return bytes!;
    }

    // Only for a privately decoded checkpoint from this store and this exact
    // address. Recheck current ownership and bytes on every borrowed lease.
    internal void RecheckAddress(string manifestSha256, CancellationToken token)
    {
        long operationStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long read = 0, validation = 0, local = 0, retained = 0;
        CompilerStageOperationOutcome outcome = CompilerStageOperationOutcome.Failed;
        try
        {
            _ = ReadVerifiedManifest(manifestSha256, token, out long start, out long addressValidationTicks,
                out local, out retained, out read);
            validation = addressValidationTicks + System.Diagnostics.Stopwatch.GetTimestamp() - start;
            Interlocked.Add(ref validationTicks, validation);
            outcome = CompilerStageOperationOutcome.Completed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = CompilerStageOperationOutcome.Canceled;
            throw;
        }
        finally { RecordOperation(manifestSha256, CompilerStageOperationKind.OwnershipRecheck, outcome,
            operationStart, read, validation, local, retained); }
    }

    internal (CompilerStageGraph Graph, byte[] Payload) Open(string manifestSha256, CancellationToken token)
    {
        long operationStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long read = 0, validation = 0, local = 0, retained = 0;
        CompilerStageOperationOutcome outcome = CompilerStageOperationOutcome.Failed;
        try
        {
            byte[] bytes = ReadVerifiedManifest(manifestSha256, token, out long validationStart, out long addressValidationTicks,
                out local, out retained, out read);
            Entry? entry;
            try { entry = JsonSerializer.Deserialize<Entry>(bytes, Options); }
            catch (JsonException error)
            {
                throw new InvalidDataException("Invalid compiler stage manifest schema or fields.", error);
            }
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
            validation = addressValidationTicks + System.Diagnostics.Stopwatch.GetTimestamp() - validationStart;
            Interlocked.Add(ref validationTicks, validation);
            outcome = CompilerStageOperationOutcome.Completed;
            return (entry.Graph, entry.Payload);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = CompilerStageOperationOutcome.Canceled;
            throw;
        }
        finally { RecordOperation(manifestSha256, CompilerStageOperationKind.Open, outcome,
            operationStart, read, validation, local, retained); }
    }

    private void RecordOperation(string address, CompilerStageOperationKind kind,
        CompilerStageOperationOutcome outcome, long started, long readTicks, long validationTicks,
        long localBytes, long retainedBytes)
    {
        if (!CompilerStageGraph.Digest(address)) return;
        TimeSpan total = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        Volatile.Write(ref latestOperation, new CompilerStageOperationMeasurement(address, kind, outcome,
            total, outcome == CompilerStageOperationOutcome.Completed ?
                System.Diagnostics.Stopwatch.GetElapsedTime(0, readTicks) : null,
            outcome == CompilerStageOperationOutcome.Completed ?
                System.Diagnostics.Stopwatch.GetElapsedTime(0, validationTicks) : null,
            outcome == CompilerStageOperationOutcome.Completed ? localBytes : null,
            outcome == CompilerStageOperationOutcome.Completed ? retainedBytes : null));
    }

    private static byte[] HashBytes(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const int block = 1024 * 1024;
        if (!token.CanBeCanceled || bytes.Length <= block) return SHA256.HashData(bytes);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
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
        using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = input.Length;
        if (length is < 1 or > MaximumEntryBytes)
            throw new InvalidDataException("Compiler stage entry is outside its byte budget.");
        byte[] bytes = new byte[checked((int)length)];
        for (int offset = 0; offset < bytes.Length; offset += 65536)
        {
            token.ThrowIfCancellationRequested();
            try { input.ReadExactly(bytes.AsSpan(offset, Math.Min(65536, bytes.Length - offset))); }
            catch (EndOfStreamException error)
            {
                token.ThrowIfCancellationRequested();
                throw new InvalidDataException("Compiler stage entry shrank during read.", error);
            }
        }
        if (input.ReadByte() != -1 || input.Length != length)
            throw new InvalidDataException("Compiler stage entry changed during read.");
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
    [JsonIgnore]
    public CompilerStageOperationMeasurement? LatestOperation { get; init; }
    [JsonIgnore]
    public CompilerStageCollectionMeasurement? LatestCollection { get; init; }
}

public enum CompilerStageOperationKind { Open, OwnershipRecheck, Retain }
public enum CompilerStageOperationOutcome { Completed, Canceled, Failed }

/// <summary>Latest local collection invocation. Queried entries count authority requests,
/// examined bytes count completed local reads, and removed bytes count the sizes
/// associated with successful deletion calls under the retained-copy callback.</summary>
public sealed record CompilerStageCollectionMeasurement(CompilerStageOperationOutcome Outcome,
    TimeSpan Total, TimeSpan LockWait, long QueriedEntries, long ExaminedEntries, long ExaminedBytes,
    long RemovedEntries, long RemovedBytes);

public sealed record CompilerStageOperationMeasurement(string ManifestSha256,
    CompilerStageOperationKind Kind, CompilerStageOperationOutcome Outcome, TimeSpan Total,
    TimeSpan? Read, TimeSpan? Validation, long? LocalBytes, long? RetainedBytes)
{
    public TimeSpan? LockWait { get; init; }
    public TimeSpan? LocalWrite { get; init; }
    public TimeSpan? RetainedPublication { get; init; }
    public long? BytesWritten { get; init; }
}
