using System.Security.Cryptography;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.Cli;

/// <summary>Builds a candidate generated-source order manifest from pinned captured evidence.</summary>
/// <summary>Runs the captured Csc generated-source order producer and independent Core audit.</summary>
public static class GeneratedSourceOrderCommand
{
    private sealed record Options(string Workspace, string Profile, string ProfileSha,
        string CoreIndex, string CoreIndexSha, string CoreClosureSha, string DriverLog,
        string DriverLogSha, string Pdb, string PdbSha, string Output);

    /// <summary>Validates pinned inputs and writes a new candidate manifest after the audit passes.</summary>
    public static int Run(string[] args)
    {
        try
        {
            Options options = Parse(args);
            byte[] profile = ReadPinned(options.Profile, CscClosureProfileV1.MaxProfileBytes,
                options.ProfileSha, "Csc closure profile");
            byte[] coreIndex = ReadPinned(options.CoreIndex, BridgeSegmentIndexImporterV2.MaxIndexBytes,
                options.CoreIndexSha, "Core V2 index");
            byte[] driverLog = ReadPinned(options.DriverLog, CscGeneratedSourceOrderProducerV1.MaxDriverLogBytes,
                options.DriverLogSha, "GeneratorDriver log");
            byte[] pdb = ReadPinned(options.Pdb, 32 * 1024 * 1024, options.PdbSha, "portable PDB");
            string workspace = ExistingDirectory(options.Workspace);
            string output = AbsolutePath(options.Output, "output");
            if (File.Exists(output) || Directory.Exists(output))
                throw new InvalidDataException("Output path already exists; refusing overwrite.");
            if (new[] { options.Profile, options.CoreIndex, options.DriverLog, options.Pdb }
                .Select(Path.GetFullPath).Contains(output, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Output path must be distinct from all pinned inputs.");
            string parent = Path.GetDirectoryName(output) ?? throw new InvalidDataException("Output path has no parent.");
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Output parent directory must already exist.");

            CscGeneratedSourceOrderProducerV1.Produced produced =
                CscGeneratedSourceOrderProducerV1.CreateCandidate(workspace,
                    profile, options.ProfileSha, coreIndex, options.CoreIndexSha,
                    options.CoreClosureSha, driverLog, options.DriverLogSha,
                    pdb, options.PdbSha);
            WriteNewFile(output, produced.ManifestBytes);
            Console.WriteLine($"CandidateOnly generated-source order manifest={output} sha256={produced.ManifestSha256} generated={produced.Audit.GeneratedSources} pdbGeneratedDocuments={produced.Audit.PdbGeneratedDocuments} execution={produced.Audit.Execution} provenance={produced.Audit.Provenance} admission={produced.Audit.Admission}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or
                                   UnauthorizedAccessException or System.Text.Json.JsonException or
                                   OverflowException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static Options Parse(string[] args)
    {
        if (args.Length < 2 || args[0] != "bridge" || args[1] != "produce-csc-generated-order" ||
            (args.Length - 2) % 2 != 0)
            throw new ArgumentException("Expected bridge produce-csc-generated-order followed by flag/value pairs.");
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            string name = args[i];
            if (!KnownFlags.Contains(name) || !values.TryAdd(name, args[i + 1]))
                throw new ArgumentException("Unknown or duplicate option: " + name);
        }
        if (values.Count != KnownFlags.Count || KnownFlags.Any(name => !values.ContainsKey(name)))
            throw new ArgumentException("All generated-order producer options are required.");

        return new(AbsolutePath(values["--workspace"], "workspace"),
            AbsolutePath(values["--profile"], "profile"), Sha(values["--profile-sha256"], "profile SHA-256"),
            AbsolutePath(values["--core-index"], "Core index"), Sha(values["--core-index-sha256"], "Core index SHA-256"),
            Sha(values["--core-closure-sha256"], "Core closure SHA-256"),
            AbsolutePath(values["--driver-log"], "GeneratorDriver log"), Sha(values["--driver-log-sha256"], "GeneratorDriver log SHA-256"),
            AbsolutePath(values["--pdb"], "PDB"), Sha(values["--pdb-sha256"], "PDB SHA-256"),
            AbsolutePath(values["--output"], "output"));
    }

    private static readonly HashSet<string> KnownFlags = new(StringComparer.Ordinal)
    {
        "--workspace", "--profile", "--profile-sha256", "--core-index", "--core-index-sha256",
        "--core-closure-sha256", "--driver-log", "--driver-log-sha256", "--pdb", "--pdb-sha256", "--output"
    };

    private static string AbsolutePath(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            throw new ArgumentException(name + " path must be absolute.");
        return Path.GetFullPath(value);
    }

    private static string ExistingDirectory(string value)
    {
        string path = AbsolutePath(value, "workspace");
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Workspace does not exist.");
        return path;
    }

    private static string Sha(string value, string name) => value.Length == 64 && value.All(Uri.IsHexDigit)
        ? value.ToLowerInvariant() : throw new ArgumentException(name + " must be 64 hexadecimal characters.");

    private static byte[] ReadPinned(string path, int maximumBytes, string expectedSha, string name)
    {
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.Length < 1 || info.Length > maximumBytes)
            throw new InvalidDataException(name + " is missing or outside its byte bound.");
        byte[] bytes = File.ReadAllBytes(path);
        if (!Convert.ToHexStringLower(SHA256.HashData(bytes)).Equals(expectedSha, StringComparison.Ordinal))
            throw new InvalidDataException(name + " differs from its external SHA-256 pin.");
        return bytes;
    }

    private static void WriteNewFile(string path, byte[] bytes)
    {
        using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }
}
