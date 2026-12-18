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
        for (var parent = new DirectoryInfo(this.directory); parent is not null; parent = parent.Parent)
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
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Schedule entry exceeds budget.");
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Changing schedule entry.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    internal ScheduleCertificate Open(string key, string bir, string problem, CancellationToken token)
    {
        var bytes = Read(Location(key), token);
        var entry = JsonSerializer.Deserialize<Entry>(bytes, Options);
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
        string path = Location(key.Digest);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Entry(Schema, key.Digest,
            key.Dependencies.Single(), certificate), Options);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Schedule entry exceeds budget.");
        using var gate = CompilerStageStore.AcquireWriter(Path.Combine(directory, ".cw-schedule.lock"), token);
        token.ThrowIfCancellationRequested();
        if (File.Exists(path))
        {
            if (!bytes.AsSpan().SequenceEqual(Read(path, token)))
                throw new InvalidDataException("Conflicting immutable schedule entry.");
            return;
        }
        if (Directory.EnumerateFiles(directory, "*.cw-schedule").Take(1024).Count() == 1024)
            throw new InvalidOperationException("Schedule store entry budget exhausted.");
        string pending = Path.Combine(directory, ".cw-schedule.pending");
        if (new FileInfo(pending).LinkTarget is not null ||
            File.Exists(pending) && File.GetAttributes(pending).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Linked pending schedule entry.");
        File.Delete(pending);
        bool owned = false;
        try
        {
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                token.ThrowIfCancellationRequested();
                output.Write(bytes);
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            File.Move(pending, path);
            owned = false;
        }
        finally { if (owned) File.Delete(pending); }
    }
}