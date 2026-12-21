using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

namespace CircuitWeave.Cli;

/// <summary>Produces and independently audits the current V2+generated-order+V4 candidate join.</summary>
public static class CscOutputProfileCommand
{
    private sealed record Options(string Workspace, string Index, string IndexSha, string ClosureSha,
        string Profile, string ProfileSha, string CaptureIndexSha, string CaptureRootSha,
        string GeneratedOrder, string GeneratedOrderSha, string OutputIndex, string OutputIndexSha,
        string OutputClosureSha, string Witness, string WitnessSha, string Output);

    public static int Run(string[] args)
    {
        try
        {
            Options o = Parse(args);
            byte[] index = ReadPinned(o.Index, BridgeSegmentIndexImporterV2.MaxIndexBytes, o.IndexSha, "Core V2 index");
            byte[] profile = ReadPinned(o.Profile, CscClosureProfileV1.MaxProfileBytes, o.ProfileSha, "Csc closure profile");
            byte[] order = ReadPinned(o.GeneratedOrder, CscGeneratedSourceOrderV1.MaxManifestBytes,
                o.GeneratedOrderSha, "generated-source order manifest");
            byte[] outputIndex = ReadPinned(o.OutputIndex, BridgeSegmentIndexImporterV4.MaxIndexBytes,
                o.OutputIndexSha, "V4 output index");
            byte[] witness = ReadPinned(o.Witness, BridgeSegmentIndexImporterV4.MaxIndexBytes, o.WitnessSha,
                "V4 task-output witness");
            string workspace = ExistingDirectory(o.Workspace);
            BridgeV2IndexResult baseImport = BridgeSegmentIndexImporterV2.Import(new(index, workspace,
                o.ClosureSha.ToUpperInvariant(), o.IndexSha.ToUpperInvariant()));
            if (baseImport.State != BridgeImportState.Candidate || baseImport.Inputs is null)
                throw new InvalidDataException("Independent V2 import refused: " + baseImport.Diagnostic.Code);
            BridgeV4OutputIndexResult outputImport = BridgeSegmentIndexImporterV4.Import(new(index,
                o.ClosureSha.ToUpperInvariant(), o.IndexSha.ToUpperInvariant(), o.CaptureRootSha.ToUpperInvariant(),
                o.CaptureIndexSha.ToUpperInvariant(), profile, o.ProfileSha.ToUpperInvariant(), workspace,
                outputIndex, o.OutputClosureSha.ToUpperInvariant(), o.OutputIndexSha.ToUpperInvariant(),
                witness, o.WitnessSha.ToUpperInvariant()));
            if (outputImport.State != BridgeImportState.Candidate)
                throw new InvalidDataException("Independent V4 import refused: " + outputImport.Diagnostic.Code + ": " + outputImport.Diagnostic.Message);
            string output = NewOutput(o.Output, workspace,
                [o.Index, o.Profile, o.GeneratedOrder, o.OutputIndex, o.Witness]);
            CscCapturedCompilerOutputProfileV4.Produced produced = CscCapturedCompilerOutputProfileV4.CreateCandidate(
                profile, o.ProfileSha, index, o.IndexSha, o.ClosureSha, o.CaptureIndexSha, o.CaptureRootSha,
                order, o.GeneratedOrderSha, workspace, baseImport, outputImport);
            using (FileStream stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(produced.ProfileBytes);
            Console.WriteLine($"CandidateOnly V4 compiler-output profile={output} sha256={produced.ProfileSha256} outputs={produced.Audit.CompilerOutputs} execution={produced.Audit.Execution} provenance={produced.Audit.Provenance} admission={produced.Audit.Admission}");
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or
            UnauthorizedAccessException or JsonException or OverflowException or NotSupportedException)
        {
            Console.Error.WriteLine("V4 output-profile production refused: " + ex.Message);
            return 2;
        }
    }

    private static readonly string[] Flags = ["--workspace", "--index", "--index-sha256", "--closure-sha256",
        "--csc-profile", "--csc-profile-sha256", "--capture-index-sha256", "--capture-root-sha256",
        "--generated-order", "--generated-order-sha256", "--output-index", "--output-index-sha256",
        "--output-closure-sha256", "--task-output-witness", "--task-output-witness-sha256", "--output"];

    private static Options Parse(string[] args)
    {
        if (args.Length < 2 || args[0] != "bridge" || args[1] != "produce-csc-output-profile" ||
            (args.Length - 2) % 2 != 0) throw new ArgumentException("Expected bridge produce-csc-output-profile with flag/value pairs.");
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
            if (!Flags.Contains(args[i], StringComparer.Ordinal) || string.IsNullOrWhiteSpace(args[i + 1]) || !values.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unknown, duplicate, or empty option " + args[i]);
        if (values.Count != Flags.Length) throw new ArgumentException("All 16 output-profile options are required.");
        foreach (string flag in new[] { "--workspace", "--index", "--csc-profile", "--generated-order", "--output-index", "--task-output-witness", "--output" })
            if (!Path.IsPathFullyQualified(values[flag])) throw new ArgumentException("Absolute path required for " + flag);
        foreach (string flag in new[] { "--index-sha256", "--closure-sha256", "--csc-profile-sha256", "--capture-index-sha256", "--capture-root-sha256", "--generated-order-sha256", "--output-index-sha256", "--output-closure-sha256", "--task-output-witness-sha256" })
            RequireSha(values[flag], flag);
        return new(values["--workspace"], values["--index"], values["--index-sha256"], values["--closure-sha256"],
            values["--csc-profile"], values["--csc-profile-sha256"], values["--capture-index-sha256"], values["--capture-root-sha256"],
            values["--generated-order"], values["--generated-order-sha256"], values["--output-index"], values["--output-index-sha256"],
            values["--output-closure-sha256"], values["--task-output-witness"], values["--task-output-witness-sha256"], values["--output"]);
    }

    private static byte[] ReadPinned(string path, int max, string sha, string name)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length == 0 || bytes.Length > max || !Eq(Hash(bytes), sha)) throw new InvalidDataException(name + " is empty, oversized, or differs from its external pin.");
        return bytes;
    }
    private static string ExistingDirectory(string path) => Directory.Exists(path) ? Path.GetFullPath(path) : throw new DirectoryNotFoundException(path);
    private static string NewOutput(string path, string workspace, IEnumerable<string> inputs)
    {
        string full = Path.GetFullPath(path);
        if (File.Exists(full) || Directory.Exists(full)) throw new IOException("Refusing to overwrite output " + full);
        if (!Directory.Exists(Path.GetDirectoryName(full))) throw new DirectoryNotFoundException("Output parent must exist.");
        if (inputs.Select(Path.GetFullPath).Contains(full, StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException("Output aliases a pinned input.");
        string relative = Path.GetRelativePath(Path.GetFullPath(workspace), full);
        if (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative)) throw new InvalidDataException("Output must stay outside the imported evidence workspace.");
        return full;
    }
    private static void RequireSha(string value, string name) { if (value.Length != 64 || !value.All(Uri.IsHexDigit)) throw new ArgumentException(name + " must be SHA-256."); }
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool Eq(string a, string b) => StringComparer.OrdinalIgnoreCase.Equals(a, b);
}
