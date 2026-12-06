using System.Security.Cryptography;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt;

/// <summary>
/// Versioned, candidate-only file transport for the existing CIRCT scalar emitter.
/// This never executes a tool, authorizes an isolation policy, or verifies RTL.
/// The native caller must first satisfy CW-INT-14 independently.
/// </summary>
public static class CirctCandidateWorkspace
{
    public const string ContractVersion = "cw-int08-scalar-files/v2";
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
        // Raw P10 observations are retained for audit/recheck. They describe
        // processes, not a trusted isolation certificate or RTL proof.
        public ToolAuditRecord? VersionToolAudit { get; init; }
        public ToolAuditRecord? ExportToolAudit { get; init; }
        // Audit digests are workspace-scoped observations, deliberately
        // separate from portable lowering identity.
        public string VersionAuditSha256 { get; init; } = "";
        public string ExportAuditSha256 { get; init; } = "";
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
                QualifiedExecutableSha256(emitted.VersionToolAudit?.ToolId),
                StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(emitted.SystemVerilogText))
            Refuse("HWC0715", "Unqualified or stale CIRCT scalar candidate.");

        if (string.IsNullOrWhiteSpace(emitted.SystemVerilogText) ||
            emitted.ToolStderr is null)
            Refuse("HWC0715", "Native emission output is missing.");
        if (!ValidAudits(emitted.VersionToolAudit, emitted.ExportToolAudit,
                emitted.SystemVerilogText, emitted.ToolStderr))
            Refuse("HWC0715", "Missing or contradictory P10 version/export process audit.");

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
        FileStream? ownedSv = null;
        FileStream? ownedList = null;
        bool committed = false;
        Exception? materializationFailure = null;
        try
        {
            try
            {
                ownedSv = WriteNew(svPath, svBytes, cancellationToken);
                ownedList = WriteNew(listPath, listBytes, cancellationToken);
            }
            catch (IOException error)
            {
                throw WorkspaceRefusal("Exclusive candidate-file creation refused: " +
                    error.GetType().Name, error);
            }
            catch (Win32Exception error)
            {
                // CreateFileW reports an occupied path as a Win32Exception,
                // while FileStream.CreateNew reports IOException. Keep the
                // public refusal contract identical on both platforms.
                throw WorkspaceRefusal("Exclusive candidate-file creation refused: " +
                    error.GetType().Name, error);
            }
            catch (UnauthorizedAccessException error)
            {
                throw WorkspaceRefusal("Candidate workspace access refused: " +
                    error.GetType().Name, error);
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
            string lowering = ComputeLoweringDigest(canonical, design.CanonicalDigest,
                lowered.ContentDigest, emitted.CirctExecutableSha256,
                emitted.VersionToolAudit!.ToolId, emitted.VersionToolAudit.StdoutSha256!,
                svName, svHash, listName, listHash);

            // HardwareBackendResult.Accepted is the historical SPI emission bit;
            // it does not mean independently accepted RTL or Verified binding.
            HardwareBackendResult candidate = new(true,
                [new RtlSourceFile(svName, Encoding.UTF8.GetString(actualSv), svHash)],
                [], lowering);
            Receipt receipt = new(candidate, listName, listHash,
                canonical, design.CanonicalDigest, lowered.ContentDigest,
                emitted.CirctExecutableSha256, module.Name)
            {
                VersionToolAudit = emitted.VersionToolAudit,
                ExportToolAudit = emitted.ExportToolAudit,
                VersionAuditSha256 = emitted.VersionToolAudit!.DeterministicDigest,
                ExportAuditSha256 = emitted.ExportToolAudit!.DeterministicDigest
            };
            RecheckAgainstDesign(design, receipt, root, cancellationToken);
            committed = true;
            return receipt;
        }
        catch (Exception error)
        {
            materializationFailure = error;
            throw;
        }
        finally
        {
            // Best-effort rollback for failed/cancelled materialization. Delete
            // through the retained file handle, never a pathname that may have
            // been replaced. If the platform or filesystem rejects handle-based
            // deletion, leave the partial output for inspection.
            if (!committed)
            {
                string? rollbackFailure = JoinFailures(
                    TryDeleteOwned(ownedSv), TryDeleteOwned(ownedList));
                if (rollbackFailure is not null && materializationFailure is not null)
                    materializationFailure.Data["CandidateWorkspace.RollbackFailure"] = rollbackFailure;
            }
            ownedSv?.Dispose();
            ownedList?.Dispose();
        }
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
                QualifiedExecutableSha256(receipt.VersionToolAudit?.ToolId) ||
            !ValidAudits(receipt.VersionToolAudit, receipt.ExportToolAudit,
                rtl.Content, null) ||
            receipt.VersionAuditSha256 != receipt.VersionToolAudit!.DeterministicDigest ||
            receipt.ExportAuditSha256 != receipt.ExportToolAudit!.DeterministicDigest)
            Refuse("HWC0716", "Invalid candidate receipt, tool audit or filelist contract.");

        byte[] sv = ReadChecked(root, rtl.Path, MaxRtlBytes, cancellationToken);
        byte[] filelist = ReadChecked(root, receipt.FileListPath, 4096, cancellationToken);
        if (Hash(sv) != rtl.Sha256 ||
            !sv.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(rtl.Content)) ||
            Hash(filelist) != receipt.FileListSha256 ||
            !filelist.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(rtl.Path + "\n")) ||
            !OneCompleteModule(rtl.Content, receipt.ModuleName))
            Refuse("HWC0716", "Candidate RTL or ordered relative filelist changed.");
        // Producer and consumer share the one canonical LF framing routine.
        // Merged v1 had a drifted literal-backslash+n consumer and always refused.
        string expectedLowering = ComputeLoweringDigest(receipt.CanonicalHwirSha256,
            receipt.ScalarAdmissionSha256, receipt.MlirSha256,
            receipt.CirctExecutableSha256, receipt.VersionToolAudit!.ToolId,
            receipt.VersionToolAudit.StdoutSha256!, rtl.Path, rtl.Sha256,
            receipt.FileListPath, receipt.FileListSha256);
        if (candidate.LoweringDigest != expectedLowering)
            Refuse("HWC0716", "Candidate lowering provenance digest changed.");
    }

    /// <summary>
    /// Independently repeat scalar HWIR admission and compare the current design
    /// against a sealed candidate. This is provenance freshness, NOT equivalence
    /// or proof that the source repository is unchanged.
    /// </summary>
    public static void RecheckAgainstDesign(HwValidatedDesign design, Receipt receipt,
        string workspaceRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(receipt);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            HardwareMlirModule lowered = new ScalarCirctMlirLowerer().LowerToMlir(
                design, new HardwareBackendOptions("circt-cli", "", null,
                    new Dictionary<string, string>()), cancellationToken);
            string canonical = new CanonicalHwirSerializer().ComputeSha256(design.Design);
            if (receipt.CanonicalHwirSha256 != canonical ||
                receipt.ScalarAdmissionSha256 != design.CanonicalDigest ||
                receipt.MlirSha256 != lowered.ContentDigest ||
                design.Design.Modules.Count != 1 ||
                receipt.ModuleName != design.Design.Modules[0].Name)
                Refuse("HWC0716", "Current validated HWIR identity or module changed.");
        }
        catch (Exception ex) when (ex is CirctScalarCandidateException or HwCanonicalException)
        {
            throw new CirctScalarCandidateException("HWC0716",
                "Current HWIR semantics or provenance could not be revalidated.");
        }
        Recheck(receipt, workspaceRoot, cancellationToken);
    }

    // ToolBridge audit records are *observations*, not a signature or
    // trusted isolation gate. Require both actual invocation records to
    // match the emitted candidate, including exit, stdout and stderr hash.
    private static bool ValidAudits(ToolAuditRecord? version, ToolAuditRecord? export,
        string sv, string? stderr)
    {
        if (version is null || export is null) return false;
        static bool Good(ToolAuditRecord record) =>
            record.ExitCode == 0 && !record.OutputTruncated &&
            record.DiagnosticCode == ToolBridgeDiagnosticCodes.Success &&
            record.ExecutableSha256 == QualifiedExecutableSha256(record.ToolId) &&
            IsSha256(record.InputSha256) && IsSha256(record.StdoutSha256) &&
            IsSha256(record.StderrSha256) &&
            !string.IsNullOrWhiteSpace(record.ToolId) &&
            record.ToolId.Length <= 128 &&
            record.ToolId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
        return Good(version) && Good(export) &&
            version.ToolId == export.ToolId &&
            export.StdoutSha256 == Hash(Encoding.UTF8.GetBytes(sv)) &&
            (stderr is null || export.StderrSha256 == Hash(Encoding.UTF8.GetBytes(stderr)));
    }

    private static string? QualifiedExecutableSha256(string? toolId) => toolId switch
    {
        "firtool" => CirctScalarCandidateEmitter.QualifiedExecutableSha256,
        "circt-opt" => CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256,
        _ => null
    };

    private static string ComputeLoweringDigest(string canonical, string admission,
        string mlir, string binary, string toolId, string versionStdoutSha256,
        string rtlPath, string rtlSha256, string fileListPath, string fileListSha256) =>
        Hash(Encoding.UTF8.GetBytes(string.Join("\n",
            ContractVersion, canonical, admission, mlir, binary,
            toolId, versionStdoutSha256, rtlPath, rtlSha256,
            fileListPath, fileListSha256) + "\n"));

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static FileStream WriteNew(string path, byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        FileStream file = CreateOwnedFile(path);
        try
        {
            token.ThrowIfCancellationRequested();
            file.Write(bytes);
            file.Flush(flushToDisk: true);
            return file;
        }
        catch (Exception error)
        {
            string? rollbackFailure = TryDeleteOwned(file);
            if (rollbackFailure is not null)
                error.Data["CandidateWorkspace.RollbackFailure"] = rollbackFailure;
            file.Dispose();
            throw;
        }
    }

    private static FileStream CreateOwnedFile(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough);

        const uint GenericWrite = 0x40000000;
        const uint DeleteAccess = 0x00010000;
        const uint ShareRead = 0x00000001;
        const uint CreateNew = 1;
        const uint WriteThrough = 0x80000000;
        SafeFileHandle handle = CreateFileW(path, GenericWrite | DeleteAccess,
            ShareRead, IntPtr.Zero, CreateNew, WriteThrough, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(error);
        }
        return new FileStream(handle, FileAccess.Write, 4096, isAsync: false);
    }

    private static string? TryDeleteOwned(FileStream? file)
    {
        if (file is null) return null;
        if (!OperatingSystem.IsWindows())
            return "Identity-bound deletion is unavailable on this platform; partial output was retained.";
        FileDispositionInfo disposition = new() { DeleteFile = true };
        try
        {
            if (SetFileInformationByHandle(file.SafeFileHandle, 4,
                    ref disposition, (uint)Marshal.SizeOf<FileDispositionInfo>()))
                return null;
            return "SetFileInformationByHandle failed with Win32 error " +
                Marshal.GetLastWin32Error() + "; partial output may remain.";
        }
        catch (Exception error) when (error is ObjectDisposedException or IOException or
            UnauthorizedAccessException)
        {
            return "Handle-based deletion failed with " + error.GetType().Name +
                "; partial output may remain.";
        }
    }

    private static string? JoinFailures(string? first, string? second) =>
        first is null ? second : second is null ? first : first + " " + second;

    private static CirctScalarCandidateException WorkspaceRefusal(string message,
        Exception original)
    {
        CirctScalarCandidateException refusal = new("HWC0716", message);
        if (original.Data["CandidateWorkspace.RollbackFailure"] is string rollbackFailure)
            refusal.Data["CandidateWorkspace.RollbackFailure"] = rollbackFailure;
        return refusal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileDispositionInfo
    {
        [MarshalAs(UnmanagedType.Bool)] public bool DeleteFile;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string fileName,
        uint desiredAccess, uint shareMode, IntPtr securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file,
        int fileInformationClass, ref FileDispositionInfo fileInformation,
        uint bufferSize);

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
        if (sv.IndexOf('\0') >= 0 || sv.Contains('`') || sv.Length == 0)
            return false;
        // Ignore comments when counting structural module tokens; a missing
        // endmodule cannot be supplied by a comment or trailing injection.
        string visible = Regex.Replace(sv, @"/\*[\s\S]*?\*/|//[^\r\n]*",
            match => new string(match.Value.Select(c =>
                c is '\r' or '\n' ? c : ' ').ToArray()),
            RegexOptions.CultureInvariant);
        MatchCollection headers = Regex.Matches(visible,
            @"(?m)^[ \t]*module[ \t]+([A-Za-z_][A-Za-z0-9_$]*)[ \t]*\(",
            RegexOptions.CultureInvariant);
        MatchCollection endings = Regex.Matches(visible,
            @"(?m)^[ \t]*endmodule\b", RegexOptions.CultureInvariant);
        return headers.Count == 1 && headers[0].Groups[1].Value == name &&
            endings.Count == 1 && endings[0].Index > headers[0].Index &&
            string.IsNullOrWhiteSpace(visible[(endings[0].Index + endings[0].Length)..]);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Refuse(string code, string reason) =>
        throw new CirctScalarCandidateException(code, reason);
}
