using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>
/// Versioned, candidate-only file transport for the existing CIRCT scalar emitter.
/// This never executes a tool, authorizes an isolation policy, or verifies RTL.
/// The native caller must first satisfy CW-INT-14 independently.
/// </summary>
public static class CirctCandidateWorkspace
{
    public const string ContractVersion = "cw-int08-scalar-files/v1";
    private const int MaxRtlBytes = 1_048_576;

    public sealed record Receipt(
        HardwareBackendResult CandidateRtl,
        string FileListPath,
        string FileListSha256,
        string CanonicalHwirSha256,
        string ScalarAdmissionSha256,
        string MlirSha256,
        string CirctExecutableSha256,
        string ModuleName)
    {
        public string TrustState => "CandidateOnly";
        public string Version => ContractVersion;
    }

    /// <summary>
    /// Freeze pre-existing native emitter output under a caller-owned workspace.
    /// Accepted in HardwareBackendResult denotes emitted candidate bytes ONLY.
    /// </summary>
    public static Receipt Materialize(
        HwValidatedDesign design, CirctScalarCandidateArtifacts emitted,
        string workspaceRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(emitted);
        cancellationToken.ThrowIfCancellationRequested();

        // The scalar lowerer independently revalidates HWIR semantics and its
        // canonical admission digest. No arbitrary MLIR or stateful design enters.
        HardwareMlirModule lowered = new ScalarCirctMlirLowerer().LowerToMlir(
            design, new HardwareBackendOptions("circt-cli", "", null,
                new Dictionary<string, string>()), cancellationToken);
        HwModule module = design.Design.Modules.Single();
        string canonical = new CanonicalHwirSerializer().ComputeSha256(design.Design);
        if (!ScalarCirctMlirLowerer.SafeName(module.Name) ||
            emitted.ModuleName != module.Name ||
            emitted.CanonicalHwirSha256 != canonical ||
            emitted.ScalarAdmissionSha256 != design.CanonicalDigest ||
            emitted.DeclaredSourceIdentitySha256 != module.Origin?.IdentityDigest ||
            emitted.MlirSha256 != lowered.ContentDigest ||
            emitted.MlirText != lowered.Text ||
            emitted.CirctVersionExitCode != 0 ||
            emitted.CirctExportExitCode != 0 ||
            !string.Equals(emitted.CirctExecutableSha256,
                CirctScalarCandidateEmitter.QualifiedExecutableSha256,
                StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(emitted.SystemVerilogText))
            Refuse("HWC0715", "Unqualified or stale CIRCT scalar candidate.");

        byte[] svBytes = Encoding.UTF8.GetBytes(emitted.SystemVerilogText);
        if (svBytes.Length is 0 or > MaxRtlBytes ||
            !string.Equals(Hash(svBytes), emitted.SystemVerilogSha256,
                StringComparison.Ordinal) ||
            !OneCompleteModule(emitted.SystemVerilogText, module.Name))
            Refuse("HWC0715", "Missing, truncated, malformed or digest-mismatched scalar SV.");

        // Deliberately fixed, single-file output name. No user-provided path or
        // filelist entry can escape the workspace; CreateNew refuses overwrite.
        string svName = module.Name + ".sv";
        string listName = module.Name + ".f";
        byte[] listBytes = Encoding.UTF8.GetBytes(svName + "\n");
        string root = RequireWorkspace(workspaceRoot);
        string svPath = Path.Combine(root, svName);
        string listPath = Path.Combine(root, listName);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            WriteNew(svPath, svBytes, cancellationToken);
            WriteNew(listPath, listBytes, cancellationToken);
        }
        catch (IOException error)
        {
            throw new CirctScalarCandidateException("HWC0716",
                "Exclusive candidate-file creation refused: " + error.GetType().Name);
        }
        catch (UnauthorizedAccessException error)
        {
            throw new CirctScalarCandidateException("HWC0716",
                "Candidate workspace access refused: " + error.GetType().Name);
        }

        // Read the real on-disk bytes back, rather than hashing an assumed
        // process stdout or returning the unverifiable in-memory candidate.
        byte[] actualSv = ReadChecked(root, svName, MaxRtlBytes, cancellationToken);
        byte[] actualList = ReadChecked(root, listName, 4096, cancellationToken);
        if (!actualSv.AsSpan().SequenceEqual(svBytes) ||
            !actualList.AsSpan().SequenceEqual(listBytes))
            Refuse("HWC0716", "Candidate changed during workspace materialization.");
        string svHash = Hash(actualSv);
        string listHash = Hash(actualList);
        string lowering = Hash(Encoding.UTF8.GetBytes(string.Join("\n",
            ContractVersion, canonical, design.CanonicalDigest,
            lowered.ContentDigest, emitted.CirctExecutableSha256,
            svName, svHash, listName, listHash) + "\n"));

        // HardwareBackendResult.Accepted is the historical SPI emission bit;
        // it does not mean independently accepted RTL or Verified binding.
        HardwareBackendResult candidate = new(true,
            [new RtlSourceFile(svName, Encoding.UTF8.GetString(actualSv), svHash)],
            [], lowering);
        Receipt receipt = new(candidate, listName, listHash,
            canonical, design.CanonicalDigest, lowered.ContentDigest,
            emitted.CirctExecutableSha256, module.Name);
        Recheck(receipt, root, cancellationToken);
        return receipt;
    }

    /// <summary>Check live bytes, filelist and symlinks again before consuming a candidate.</summary>
    public static void Recheck(Receipt receipt, string workspaceRoot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        cancellationToken.ThrowIfCancellationRequested();
        string root = RequireWorkspace(workspaceRoot);
        HardwareBackendResult candidate = receipt.CandidateRtl ??
            throw new CirctScalarCandidateException("HWC0716", "Candidate receipt is missing.");
        if (candidate.Files is null || candidate.Files.Count != 1 ||
            candidate.Files[0] is null)
            Refuse("HWC0716", "Candidate receipt has no singular RTL file.");
        RtlSourceFile rtl = candidate.Files[0];
        if (!ScalarCirctMlirLowerer.SafeName(receipt.ModuleName) ||
            receipt.FileListPath != receipt.ModuleName + ".f" ||
            !candidate.Accepted ||
            rtl.Path != receipt.ModuleName + ".sv" ||
            string.IsNullOrWhiteSpace(rtl.Content) ||
            candidate.LoweringDigest is not { Length: 64 } ||
            receipt.CanonicalHwirSha256 is not { Length: 64 } ||
            receipt.ScalarAdmissionSha256 is not { Length: 64 } ||
            receipt.MlirSha256 is not { Length: 64 } ||
            receipt.CirctExecutableSha256 !=
                CirctScalarCandidateEmitter.QualifiedExecutableSha256)
            Refuse("HWC0716", "Invalid candidate receipt or filelist contract.");

        byte[] sv = ReadChecked(root, rtl.Path, MaxRtlBytes, cancellationToken);
        byte[] filelist = ReadChecked(root, receipt.FileListPath, 4096, cancellationToken);
        if (Hash(sv) != rtl.Sha256 ||
            !sv.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(rtl.Content)) ||
            Hash(filelist) != receipt.FileListSha256 ||
            !filelist.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(rtl.Path + "\n")) ||
            !OneCompleteModule(rtl.Content, receipt.ModuleName))
            Refuse("HWC0716", "Candidate RTL or ordered relative filelist changed.");
        string expectedLowering = Hash(Encoding.UTF8.GetBytes(string.Join("\\n",
            ContractVersion, receipt.CanonicalHwirSha256,
            receipt.ScalarAdmissionSha256, receipt.MlirSha256,
            receipt.CirctExecutableSha256, rtl.Path, rtl.Sha256,
            receipt.FileListPath, receipt.FileListSha256) + "\\n"));
        if (candidate.LoweringDigest != expectedLowering)
            Refuse("HWC0716", "Candidate lowering provenance digest changed.");
    }

    private static void WriteNew(string path, byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using FileStream file = new(path, FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        file.Write(bytes);
        file.Flush(flushToDisk: true);
    }

    private static byte[] ReadChecked(string root, string relative, int maximum,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (relative != Path.GetFileName(relative) ||
            relative.Contains('\\') || relative.Contains(':') ||
            relative is "." or "..")
            Refuse("HWC0716", "Unsafe candidate relative path.");
        string absolute = Path.Combine(root, relative);
        try
        {
            FileInfo info = new(absolute);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                info.Length is <= 0 || info.Length > maximum)
                Refuse("HWC0716", "Candidate file is linked, empty or oversized.");
            byte[] data = File.ReadAllBytes(absolute);
            token.ThrowIfCancellationRequested();
            if (data.Length != info.Length ||
                (File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0)
                Refuse("HWC0716", "Candidate file changed while reading.");
            return data;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new CirctScalarCandidateException("HWC0716",
                "Candidate file missing or unreadable: " + error.GetType().Name);
        }
    }

    private static string RequireWorkspace(string workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot) ||
            !Path.IsPathFullyQualified(workspaceRoot) ||
            !Directory.Exists(workspaceRoot))
            Refuse("HWC0716", "Existing absolute workspace required.");
        try
        {
            string root = Path.GetFullPath(workspaceRoot);
            if (root != workspaceRoot)
                Refuse("HWC0716", "Workspace must have canonical absolute path.");
            for (DirectoryInfo? parent = new(root); parent is not null; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    Refuse("HWC0716", "Workspace or ancestor is a symlink.");
            return root;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new CirctScalarCandidateException("HWC0716",
                "Workspace unavailable: " + error.GetType().Name);
        }
    }

    // Defensive structural preflight, NOT a SystemVerilog parser or lint.
    // A pinned native lint is still mandatory for CW-INT-08 completion.
    private static bool OneCompleteModule(string sv, string name)
    {
        if (sv.IndexOf('\0') >= 0 || sv.Contains('`') ||
            sv.Contains("endmodule", StringComparison.Ordinal) is false)
            return false;
        MatchCollection headers = Regex.Matches(sv,
            @"(?m)^[ \t]*module[ \t]+([A-Za-z_][A-Za-z0-9_$]*)[ \t]*\(",
            RegexOptions.CultureInvariant);
        MatchCollection endings = Regex.Matches(sv,
            @"(?m)^[ \t]*endmodule\b", RegexOptions.CultureInvariant);
        return headers.Count == 1 && headers[0].Groups[1].Value == name &&
            endings.Count == 1 && endings[0].Index > headers[0].Index;
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Refuse(string code, string reason) =>
        throw new CirctScalarCandidateException(code, reason);
}
