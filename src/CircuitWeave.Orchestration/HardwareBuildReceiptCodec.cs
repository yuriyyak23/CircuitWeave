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
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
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
        return new HardwareBuildReceipt(Schema, profile, session.SourceInputsDigest,
            session.BindingsLockDigest, session.HardwareTargetDigest,
            toolchain, terminal, sha, path);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
