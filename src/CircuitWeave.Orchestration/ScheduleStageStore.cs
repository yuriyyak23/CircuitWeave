using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

/// <summary>
/// An explicit private directory of immutable schedule results. The caller supplies the stage
/// digest independently. An entry never supplies run evidence, input admission or verification.
/// </summary>
public sealed class ScheduleStageStore
{
    private const int MaximumBytes = 256 * 1024;
    private const string Schema = "circuitweave.schedule-stage/v1";
    private sealed record Entry(string Schema, string Key, string Bir, ScheduleCertificate Certificate);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 12,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly string directory;

    public ScheduleStageStore(string directory)
    {
        if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
            throw new InvalidDataException("An existing private absolute schedule store is required.");
        this.directory = Path.GetFullPath(directory);
        for (DirectoryInfo? parent = new DirectoryInfo(this.directory); parent is not null; parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Linked schedule store directories are forbidden.");
    }

    private string Location(string digest)
    {
        if (digest is not { Length: 64 } || !digest.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Expected a canonical schedule stage key.");
        return Path.Combine(directory, digest + ".cw-schedule");
    }

    private static byte[] Read(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked stage entry.");
        using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Schedule entry exceeds budget.");
        byte[] bytes = new byte[(int)input.Length];
        for (int offset = 0; offset < bytes.Length; offset += 65536)
        {
            token.ThrowIfCancellationRequested();
            input.ReadExactly(bytes.AsSpan(offset, Math.Min(65536, bytes.Length - offset)));
        }
        if (input.ReadByte() != -1) throw new InvalidDataException("Changing schedule entry.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    internal ScheduleCertificate Open(string key, string bir, string problem, CancellationToken token)
    {
        byte[] bytes = Read(Location(key), token);
        Entry? entry = JsonSerializer.Deserialize<Entry>(bytes, Options);
        if (entry is not { Schema: Schema, Certificate: { } certificate } || entry.Key != key ||
            entry.Bir != bir || certificate.ProblemDigest != problem ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(entry, Options)))
            throw new InvalidDataException("Schedule entry does not match the admitted BIR and scheduling problem.");
        // The compiler must recompute the stage key and run the full fixed-II verifier before use.
        return certificate;
    }

    internal void Retain(CompilerStageKey key, ScheduleCertificate certificate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (key.Step != CompilerStep.Schedule || key.Dependencies.IsDefault ||
            key.Dependencies is not [var parent] || !CompilerStageGraph.Digest(parent))
            throw new InvalidDataException("A schedule entry requires one canonical BIR parent.");
        string path = Location(key.Digest);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry(Schema, key.Digest,
            key.Dependencies.Single(), certificate), Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Schedule entry exceeds budget.");
        using FileStream gate = CompilerStageStore.AcquireWriter(Path.Combine(directory, ".cw-schedule.lock"), token);
        token.ThrowIfCancellationRequested();
        if (File.Exists(path))
        {
            if (!bytes.AsSpan().SequenceEqual(Read(path, token)))
                throw new InvalidDataException("Conflicting immutable schedule entry.");
            return;
        }
        const int maximumEntries = 1024;
        long remaining = (long)maximumEntries * MaximumBytes - bytes.Length;
        int count = 0;
        foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*.cw-schedule"))
        {
            token.ThrowIfCancellationRequested();
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length is < 1 or > MaximumBytes)
                throw new InvalidDataException("Invalid schedule store entry.");
            if (++count >= maximumEntries || file.Length > remaining)
                throw new InvalidOperationException("Schedule store entry budget exhausted.");
            remaining -= file.Length;
        }
        token.ThrowIfCancellationRequested();
        string pending = Path.Combine(directory, ".cw-schedule.pending");
        if (new FileInfo(pending).LinkTarget is not null ||
            File.Exists(pending) && File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked pending schedule entry.");
        File.Delete(pending);
        bool owned = false;
        try
        {
            using (FileStream output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                token.ThrowIfCancellationRequested();
                for (int offset = 0; offset < bytes.Length; offset += 65536)
                {
                    token.ThrowIfCancellationRequested();
                    output.Write(bytes, offset, Math.Min(65536, bytes.Length - offset));
                }
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(pending, path);
            owned = false;
        }
        finally
        {
            if (owned && File.Exists(pending))
            {
                if (File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("Linked pending schedule entry.");
                File.Delete(pending);
            }
        }
    }
}
