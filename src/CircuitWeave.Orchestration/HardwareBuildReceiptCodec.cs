using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;

namespace CircuitWeave.Orchestration;

/// <summary>
/// An immutable observation of this invocation, not a verification attestation.
/// Cache keys include all session pins; no receipt grants or replays evidence.
/// </summary>
public sealed record HardwareBuildReceipt(string SchemaVersion, string Profile,
    string SourceInputsDigest, string BindingsLockDigest, string TargetDigest,
    string ToolchainDigest, string TerminalState, string ReceiptSha256, string Path);

public static class HardwareBuildReceiptCodec
{
    public const string Schema = "cw.build-stage-receipt/v1";
    private static readonly CompilationStage[] OrderedStages =
    [
        CompilationStage.BindingAuthorization, CompilationStage.SymbolResolution,
        CompilationStage.SourceAdmission, CompilationStage.HardwareIrValidation,
        CompilationStage.RtlEmission, CompilationStage.IndependentVerification,
        CompilationStage.EvidencePromotion
    ];

    // P08 uses stage ordinal indexing. This is an invariant, not a negotiable format.
    public static void AssertStageOrdering()
    {
        if (!Enum.GetValues<CompilationStage>().SequenceEqual(OrderedStages) ||
            OrderedStages.Where((stage, index) => (int)stage != index).Any())
            throw new InvalidOperationException("CWO0815: CompilationStage ordinal/index regression.");
    }

    public static HardwareBuildReceipt Publish(HardwareBuildSession session, string profile,
        IReadOnlyList<CompilationStageRecord> stages, bool independentlyAccepted,
        IReadOnlyList<RtlSourceFile>? rtlFiles = null)
        => PublishCore(session, profile, stages, independentlyAccepted, rtlFiles, null);

    /// <summary>
    /// Stage receipt bytes privately, then run the caller's live-input check before
    /// atomically making the receipt visible. The guard does not make external
    /// input files an atomic snapshot and must not be treated as an attestation.
    /// </summary>
    public static HardwareBuildReceipt PublishGuarded(HardwareBuildSession session, string profile,
        IReadOnlyList<CompilationStageRecord> stages, bool independentlyAccepted,
        IReadOnlyList<RtlSourceFile>? rtlFiles, Action finalInputCheck)
    {
        ArgumentNullException.ThrowIfNull(finalInputCheck);
        return PublishCore(session, profile, stages, independentlyAccepted, rtlFiles, finalInputCheck);
    }

    private static HardwareBuildReceipt PublishCore(HardwareBuildSession session, string profile,
        IReadOnlyList<CompilationStageRecord> stages, bool independentlyAccepted,
        IReadOnlyList<RtlSourceFile>? rtlFiles, Action? finalInputCheck)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(stages);
        AssertStageOrdering();
        HardwareBuildSessionFactory.Recheck(session);
        if (profile is not ("candidate" or "accepted") ||
            stages.Count != OrderedStages.Length ||
            stages.Where((stage, i) => stage is null ||
                stage.Stage != OrderedStages[i] ||
                string.IsNullOrWhiteSpace(stage.Message) || stage.Message.Length > 8192).Any() ||
            independentlyAccepted && (profile != "accepted" ||
                stages[(int)CompilationStage.IndependentVerification].Status != CompilationStageStatus.Completed ||
                stages[(int)CompilationStage.EvidencePromotion].Status != CompilationStageStatus.Completed) ||
            profile == "candidate" && stages[(int)CompilationStage.EvidencePromotion].Status != CompilationStageStatus.NotRun)
            throw new InvalidOperationException("CWO0815: Invalid stage ordering or unjustified terminal state.");

        var artifacts = (rtlFiles ?? []).OrderBy(f => f.Path, StringComparer.Ordinal)
            .Select(f =>
            {
                if (f is null || string.IsNullOrWhiteSpace(f.Path) || f.Path.Length > 2048 ||
                    f.Path.Contains('\\') || Path.IsPathRooted(f.Path) ||
                    f.Path.Split('/').Any(x => x is "" or "." or "..") ||
                    !f.Path.EndsWith(".sv", StringComparison.Ordinal) ||
                    f.Content is null || f.Sha256 != Hash(Encoding.UTF8.GetBytes(f.Content)))
                    throw new InvalidOperationException("CWO0815: Invalid artifact content hash/path.");
                return new { f.Path, f.Sha256 };
            }).ToArray();
        if (artifacts.Length > 128 ||
            artifacts.Select(x => x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != artifacts.Length)
            throw new InvalidOperationException("CWO0815: Duplicate or unbounded artifacts.");

        string toolchain = Hash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(session.Toolchain)));
        string terminal = independentlyAccepted ? "AcceptedByCoordinator" :
            profile == "candidate" && stages[(int)CompilationStage.RtlEmission].Status ==
                CompilationStageStatus.Completed ? "UnqualifiedCandidate" : "Blocked";
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            schemaVersion = Schema,
            profile,
            session.SessionId,
            session.SourceInputsDigest,
            session.BindingsLockDigest,
            targetDigest = session.HardwareTargetDigest,
            toolchainDigest = toolchain,
            terminalState = terminal,
            stages = stages.Select((x, index) => new
            {
                ordinal = index,
                stage = x.Stage.ToString(),
                status = x.Status.ToString(),
                message = x.Message
            }).ToArray(),
            artifacts,
            trust = "Stage observation; independent evidence must be checked separately."
        }));
        if (bytes.Length > 256 * 1024)
            throw new InvalidOperationException("CWO0815: Stage receipt exceeds bounded replay format.");
        string sha = Hash(bytes);
        string path = System.IO.Path.Combine(session.WorkspaceRoot, "stage-" + sha + ".json");
        if (finalInputCheck is null)
        {
            // Keep the established, unguarded API semantics for existing callers.
            if (File.Exists(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                    throw new InvalidOperationException("CWO0815: Existing receipt mutated.");
            }
            else
            {
                try
                {
                    using FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 4096, FileOptions.WriteThrough);
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                catch (IOException) when (File.Exists(path))
                {
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                        !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                        throw new InvalidOperationException("CWO0815: Concurrent receipt mutation.");
                }
            }
            HardwareBuildSessionFactory.Recheck(session);
        }
        else
        {
            // An unsuccessful guard leaves an inert temp file in this unique session.
            // Never delete a path that another actor could have replaced.
            string staged = System.IO.Path.Combine(session.WorkspaceRoot,
                ".cw-stage-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (FileStream stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            finalInputCheck();
            HardwareBuildSessionFactory.Recheck(session);
            if (!MatchesExpectedFile(staged, bytes))
                throw new InvalidOperationException("CWO0815: Staged receipt changed.");
            // The unique session is caller-owned, not a filesystem snapshot. The
            // external guard and path checks cannot prevent a concurrent replacement
            // between this check and move on every supported filesystem.
            try
            {
                File.Move(staged, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // An exact existing receipt is an idempotent retry, but only after
                // the guard has run. Retain the unused staged file rather than
                // deleting a path which could have been replaced concurrently.
                if (!MatchesExpectedFile(path, bytes))
                    throw new InvalidOperationException("CWO0815: Existing receipt mutated.");
            }
        }
        return new HardwareBuildReceipt(Schema, profile, session.SourceInputsDigest,
            session.BindingsLockDigest, session.HardwareTargetDigest,
            toolchain, terminal, sha, path);
    }

    private static bool MatchesExpectedFile(string path, byte[] expected)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            return false;
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        if (stream.Length != expected.Length)
            return false;
        byte[] actual = new byte[expected.Length];
        stream.ReadExactly(actual);
        return stream.ReadByte() == -1 && actual.AsSpan().SequenceEqual(expected);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
