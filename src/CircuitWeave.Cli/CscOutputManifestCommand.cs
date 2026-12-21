using System.Security.Cryptography;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.Cli;

/// <summary>Builds a pinned unqualified compiler-output manifest for independent Core import.</summary>
public static class CscOutputManifestCommand
{
    private sealed record Options(string Workspace, string CoreIndex, string CoreIndexSha,
        string CoreClosureSha, string Profile, string ProfileSha, string CaptureIndexSha,
        string CaptureRootSha, string Inventory, string InventorySha, string Crosswalk,
        string CrosswalkSha, string Comparison, string ComparisonSha, string Output);

    public static int Run(string[] args)
    {
        try
        {
            Options options = Parse(args);
            byte[] index = ReadPinned(options.CoreIndex, BridgeSegmentIndexImporterV2.MaxIndexBytes,
                options.CoreIndexSha, "Core V2 index");
            byte[] profile = ReadPinned(options.Profile, CscClosureProfileV1.MaxProfileBytes,
                options.ProfileSha, "Csc closure profile");
            byte[] inventory = ReadPinned(options.Inventory, CscCapturedOutputManifestProducerV1.MaxInventoryBytes,
                options.InventorySha, "Csc output inventory");
            byte[] crosswalk = ReadPinned(options.Crosswalk, CscCapturedOutputManifestProducerV1.MaxCrosswalkBytes,
                options.CrosswalkSha, "Csc task crosswalk");
            byte[] comparison = ReadPinned(options.Comparison, CscCapturedOutputManifestProducerV1.MaxComparisonBytes,
                options.ComparisonSha, "direct PE comparison");

            string workspace = ExistingDirectory(options.Workspace);
            string output = AbsolutePath(options.Output, "output");
            if (File.Exists(output) || Directory.Exists(output))
                throw new InvalidDataException("Output path already exists; refusing overwrite.");
            string[] inputPaths = [options.CoreIndex, options.Profile, options.Inventory,
                options.Crosswalk, options.Comparison];
            if (inputPaths.Select(Path.GetFullPath).Contains(output, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Output path must be distinct from all pinned inputs.");
            string parent = Path.GetDirectoryName(output) ?? throw new InvalidDataException("Output path has no parent directory.");
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Output parent directory must already exist.");

            CscCapturedOutputManifestProducerV1.Produced produced =
                CscCapturedOutputManifestProducerV1.CreateCandidate(workspace,
                    index, options.CoreIndexSha, options.CoreClosureSha,
                    profile, options.ProfileSha, options.CaptureIndexSha, options.CaptureRootSha,
                    inventory, options.InventorySha, crosswalk, options.CrosswalkSha,
                    comparison, options.ComparisonSha);
            WriteNewFile(output, produced.ManifestBytes);
            Console.WriteLine($"CandidateOnly output manifest={output} sha256={produced.ManifestSha256} rows={produced.ParsedManifest.Outputs.Length} resource={produced.ParsedManifest.ResourceOutputStatus} execution={produced.Execution} provenance={produced.Provenance} admission={produced.Admission}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
                                   InvalidDataException or System.Text.Json.JsonException or
                                   OverflowException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static Options Parse(string[] args)
    {
        if (args.Length < 2 || args[0] != "bridge" || args[1] != "produce-csc-output-manifest" ||
            (args.Length - 2) % 2 != 0)
            throw new ArgumentException("Expected bridge produce-csc-output-manifest followed by flag/value pairs.");
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            string name = args[i];
            if (!KnownFlags.Contains(name) || string.IsNullOrWhiteSpace(args[i + 1]) ||
                !values.TryAdd(name, args[i + 1]))
                throw new ArgumentException("Unknown, duplicate, or empty option: " + name);
        }
        if (values.Count != KnownFlags.Count || KnownFlags.Any(x => !values.ContainsKey(x)))
            throw new ArgumentException("All output-manifest producer options are required.");
        return new(AbsolutePath(values["--workspace"], "workspace"),
            AbsolutePath(values["--core-index"], "Core index"), Sha(values["--core-index-sha256"], "Core index SHA-256"),
            Sha(values["--core-closure-sha256"], "Core closure SHA-256"),
            AbsolutePath(values["--csc-profile"], "Csc profile"), Sha(values["--csc-profile-sha256"], "Csc profile SHA-256"),
            Sha(values["--capture-index-sha256"], "capture index SHA-256"), Sha(values["--capture-root-sha256"], "capture root SHA-256"),
            AbsolutePath(values["--output-inventory"], "output inventory"), Sha(values["--output-inventory-sha256"], "output inventory SHA-256"),
            AbsolutePath(values["--task-crosswalk"], "task crosswalk"), Sha(values["--task-crosswalk-sha256"], "task crosswalk SHA-256"),
            AbsolutePath(values["--direct-comparison"], "direct comparison"), Sha(values["--direct-comparison-sha256"], "direct comparison SHA-256"),
            AbsolutePath(values["--output"], "output"));
    }

    private static readonly HashSet<string> KnownFlags = new(StringComparer.Ordinal)
    {
        "--workspace", "--core-index", "--core-index-sha256", "--core-closure-sha256",
        "--csc-profile", "--csc-profile-sha256", "--capture-index-sha256", "--capture-root-sha256",
        "--output-inventory", "--output-inventory-sha256", "--task-crosswalk", "--task-crosswalk-sha256",
        "--direct-comparison", "--direct-comparison-sha256", "--output"
    };

    private static string AbsolutePath(string value, string name) =>
        !string.IsNullOrWhiteSpace(value) && Path.IsPathFullyQualified(value)
            ? Path.GetFullPath(value) : throw new ArgumentException(name + " path must be absolute.");

    private static string ExistingDirectory(string value)
    {
        string path = AbsolutePath(value, "workspace");
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Workspace does not exist.");
        return path;
    }

    private static string Sha(string value, string name) =>
        value.Length == 64 && value.All(Uri.IsHexDigit)
            ? value.ToLowerInvariant() : throw new ArgumentException(name + " must be 64 hexadecimal characters.");

    private static byte[] ReadPinned(string path, int maxBytes, string expectedSha, string name)
    {
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.Length is < 1 || info.Length > maxBytes)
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
