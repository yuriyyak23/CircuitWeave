using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Orchestration;

/// <summary>Bounded immutable content store for a complete compiler stage graph and its payload.</summary>
public sealed class CompilerStageStore
{
    private const int MaximumEntryBytes = 64 * 1024 * 1024;
    private const int MaximumEntries = 1024;
    private const string Schema = "circuitweave.compiler-stage-manifest/v1";
    private sealed record Entry(string Schema, CompilerStageGraph Graph, string PayloadSha256, byte[] Payload);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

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

    private long opens, readBytes, writes, writtenBytes, validatedEntries;
    public CompilerStageStoreMetrics Metrics => new(Interlocked.Read(ref opens), Interlocked.Read(ref readBytes),
        Interlocked.Read(ref writes), Interlocked.Read(ref writtenBytes), Interlocked.Read(ref validatedEntries));

    internal IEnumerable<(string Address, CompilerStageGraph Graph, byte[] Payload)> Discover(
        string semanticKey, CompilerStep terminal, CancellationToken token)
    {
        if (WorkspaceCheckpoints is null) yield break;
        int count = 0;
        long bytes = 0;
        foreach (string pin in WorkspaceCheckpoints(token))
        {
            token.ThrowIfCancellationRequested();
            if (++count > MaximumEntries)
                throw new InvalidDataException("Workspace checkpoint discovery budget exceeded.");
            var entry = Open(pin, token);
            bytes += entry.Payload.Length;
            if (bytes > 1024L * 1024 * 1024)
                throw new InvalidDataException("Workspace checkpoint discovery byte budget exceeded.");
            var keys = entry.Graph.Keys;
            if (keys[0].Digest == semanticKey && keys[^1].Step <= terminal)
                yield return (pin, entry.Graph, entry.Payload);
        }
    }

    // Open a discovered manifest without rereading it. Discovery yielded this exact
    // validated object during the current invocation, so the address and graph stay pinned.
    internal (CompilerStageGraph Graph, byte[] Payload) OpenDiscovered(
        string address, CompilerStageGraph graph, byte[] payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (graph.Keys.IsDefaultOrEmpty || payload is null || !Digest(address) ||
            !graph.Keys.Any(key => key.Digest == address))
            throw new InvalidDataException("Invalid discovered compiler stage.");
        return (graph, payload);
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
        ValidateGraph(graph);
        if (payload.Length > MaximumEntryBytes * 3 / 4)
            throw new InvalidDataException("Compiler stage payload exceeds its byte budget.");
        string payloadDigest = Convert.ToHexStringLower(SHA256.HashData(payload));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry(Schema, graph, payloadDigest, payload), Options);
        if (bytes.Length > MaximumEntryBytes)
            throw new InvalidDataException("Compiler stage entry exceeds its byte budget.");
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string path = Location(digest);
        using var gate = LockStore();
        token.ThrowIfCancellationRequested();
        if (File.Exists(path))
        {
            byte[] existing = Read(path, token);
            if (!bytes.AsSpan().SequenceEqual(existing))
                throw new InvalidDataException("Conflicting immutable compiler stage entry.");
            commitRetained?.Invoke(graph, bytes, token);
            return digest;
        }
        var entries = new DirectoryInfo(directory).EnumerateFiles("*.cw-stage").Take(MaximumEntries).ToArray();
        const long maximumStoreBytes = 1024L * 1024 * 1024;
        if (entries.Length >= MaximumEntries || entries.Sum(file => file.Length) > maximumStoreBytes - bytes.Length)
            throw new InvalidOperationException("Compiler stage store entry budget exhausted.");
        string pending = Path.Combine(directory, ".cw-stage.pending");
        if (File.Exists(pending)) File.Delete(pending);
        try
        {
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            // A retained checkpoint becomes authoritative before the local cache entry is visible.
            commitRetained?.Invoke(graph, bytes, token);
            File.Move(pending, path);
            Interlocked.Increment(ref writes);
            Interlocked.Add(ref writtenBytes, bytes.Length);
        }
        finally
        {
            if (File.Exists(pending)) File.Delete(pending);
        }
        return digest;
    }

    /// <summary>Evict only local cache entries whose retained copy is readable and byte-identical.</summary>
    public void CollectRetainedCopies(Func<string, Action<byte[]>, CancellationToken, bool> withRetained,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(withRetained);

        using var gate = LockStore();
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.cw-stage"))
        {
            token.ThrowIfCancellationRequested();
            string digest = Path.GetFileNameWithoutExtension(file.Name);
            if (!Digest(digest)) continue;
            withRetained(digest, retained =>
            {
                byte[] local = Read(file.FullName, token);
                if (Convert.ToHexStringLower(SHA256.HashData(retained)) != digest ||
                    !retained.AsSpan().SequenceEqual(local))
                    throw new InvalidDataException("Local checkpoint does not match its retained copy.");
                token.ThrowIfCancellationRequested();
                File.Delete(file.FullName);
            }, token);
        }
    }

    private FileStream LockStore() => new(Path.Combine(directory, ".cw-stage.lock"),
        FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    internal (CompilerStageGraph Graph, byte[] Payload) Open(string manifestSha256, CancellationToken token)
    {
        string path = Location(manifestSha256);
        byte[] bytes;
        try { bytes = Read(path, token); }
        catch (FileNotFoundException) when (openRetained is not null)
        {
            bytes = openRetained(manifestSha256, token)
                ?? throw new FileNotFoundException("Checkpoint is unavailable in the local store and retained project.", path);
            if (bytes.Length is < 1 or > MaximumEntryBytes)
                throw new InvalidDataException("Retained checkpoint exceeds the stage entry budget.");
        }
        Interlocked.Increment(ref opens);
        Interlocked.Add(ref readBytes, bytes.Length);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(manifestSha256)))
            throw new InvalidDataException("Compiler stage manifest address mismatch.");
        var entry = JsonSerializer.Deserialize<Entry>(bytes, Options);
        if (entry is not { Schema: Schema, Graph.Keys.IsDefaultOrEmpty: false } || entry.Payload is null ||
            !StringComparer.Ordinal.Equals(entry.PayloadSha256,
                Convert.ToHexStringLower(SHA256.HashData(entry.Payload))) ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(entry, Options)))
            throw new InvalidDataException("Invalid compiler stage manifest or payload.");
        ValidateGraph(entry.Graph);
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref validatedEntries);
        return (entry.Graph, entry.Payload);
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
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Compiler stage entry changed during read.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static void ValidateGraph(CompilerStageGraph graph)
    {
        if (graph.Keys.IsDefaultOrEmpty || graph.Keys.Length > Enum.GetValues<CompilerStep>().Length)
            throw new InvalidDataException("Invalid compiler stage graph size.");
        var seen = new Dictionary<CompilerStep, string>();
        var digests = new HashSet<string>(StringComparer.Ordinal);
        int prior = -1;
        foreach (var key in graph.Keys)
        {
            if (key is null || !Enum.IsDefined(key.Step) || (int)key.Step <= prior ||
                !Digest(key.Digest) || !digests.Add(key.Digest) || key.Dependencies.IsDefault)
                throw new InvalidDataException("Invalid compiler stage key.");
            CompilerStep[] parents = key.Step switch
            {
                CompilerStep.Semantic => [],
                CompilerStep.Bir => [CompilerStep.Semantic],
                CompilerStep.Architecture or CompilerStep.Schedule => [CompilerStep.Bir],
                CompilerStep.Hwir when seen.ContainsKey(CompilerStep.Schedule) => [CompilerStep.Architecture, CompilerStep.Schedule],
                CompilerStep.Hwir => [CompilerStep.Architecture],
                CompilerStep.Rtl => [CompilerStep.Hwir],
                CompilerStep.Publication when seen.ContainsKey(CompilerStep.Rtl) => [CompilerStep.Hwir, CompilerStep.Rtl],
                CompilerStep.Publication => [CompilerStep.Hwir],
                _ => throw new InvalidDataException("Unknown compiler stage.")
            };
            if (parents.Any(parent => !seen.ContainsKey(parent)) ||
                !key.Dependencies.SequenceEqual(parents.Select(parent => seen[parent]), StringComparer.Ordinal))
                throw new InvalidDataException("Invalid compiler stage dependencies.");
            seen.Add(key.Step, key.Digest);
            prior = (int)key.Step;
        }
    }

    private static bool Digest(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
}

public readonly record struct CompilerStageStoreMetrics(long ManifestOpens, long ManifestBytesRead,
    long LocalWrites, long LocalBytesWritten, long IntegrityValidations);
