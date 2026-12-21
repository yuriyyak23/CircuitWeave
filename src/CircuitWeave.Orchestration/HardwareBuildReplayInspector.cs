using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>
/// Describes which input identity has changed since a previously recorded stage
/// observation. No state in this API means Validated, Verified or executable resume.
/// </summary>
public enum HardwareBuildReplayStatus
{
    RequiresExecution,
    InputsInvalidated
}

public sealed record HardwareBuildReplayAssessment(
    string SchemaVersion,
    HardwareBuildReplayStatus Status,
    string SessionId,
    string StageReceiptSha256,
    string RecordedProfile,
    string RecordedTerminalState,
    IReadOnlyList<string> InvalidatedInputs,
    IReadOnlyList<CompilationStage> StagesRequiringExecution)
{
    public const string Schema = "cw.build-replay-assessment/v1";
}

/// <summary>
/// Read-only S3/S9 receipt inspector. Checks an externally pinned, existing stage
/// receipt against an independently pinned owned session and current identities.
/// It MUST NOT replay tools, skip verification, return Accepted or write artifacts.
/// </summary>
public static class HardwareBuildReplayInspector
{
    private const long MaxReceiptBytes = 256 * 1024;
    private static readonly CompilationStage[] OrderedStages = Enum.GetValues<CompilationStage>();

    public static HardwareBuildReplayAssessment Inspect(
        HardwareBuildSession pinnedSession,
        string expectedStageReceiptSha256,
        string currentSourceInputsDigest,
        string currentBindingsLockDigest,
        string currentTargetDigest,
        HwToolchainIdentity currentToolchain)
    {
        ArgumentNullException.ThrowIfNull(pinnedSession);
        ArgumentNullException.ThrowIfNull(currentToolchain);
        HardwareBuildReceiptCodec.AssertStageOrdering();
        HardwareBuildSessionFactory.Recheck(pinnedSession);
        if (!HardwareBuildSession.IsSha256(expectedStageReceiptSha256) ||
            !HardwareBuildSession.IsSha256(currentSourceInputsDigest) ||
            !HardwareBuildSession.IsSha256(currentBindingsLockDigest) ||
            !HardwareBuildSession.IsSha256(currentTargetDigest))
            throw new InvalidOperationException("CWO0815: Exact SHA-256 pins are required for replay inspection.");

        string receiptFile = Path.Combine(pinnedSession.WorkspaceRoot,
            "stage-" + expectedStageReceiptSha256 + ".json");
        if (!File.Exists(receiptFile) ||
            (File.GetAttributes(receiptFile) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("CWO0815: Missing or linked pinned stage receipt.");
        long length = new FileInfo(receiptFile).Length;
        if (length is <= 0 or > MaxReceiptBytes)
            throw new InvalidOperationException("CWO0815: Stage receipt size is out of bounds.");
        byte[] observed = File.ReadAllBytes(receiptFile);
        if (observed.Length is <= 0 or > (int)MaxReceiptBytes ||
            !string.Equals(Hash(observed), expectedStageReceiptSha256, StringComparison.Ordinal))
            throw new InvalidOperationException("CWO0815: Stage receipt mutated since the external pin.");

        using JsonDocument document = JsonDocument.Parse(observed, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 12
        });
        JsonElement root = document.RootElement;
        string[] rootProperties =
        [
            "schemaVersion", "profile", "SessionId", "SourceInputsDigest",
            "BindingsLockDigest", "targetDigest", "toolchainDigest",
            "terminalState", "stages", "artifacts", "trust"
        ];
        if (!Exactly(root, rootProperties) ||
            root.GetProperty("schemaVersion").GetString() != HardwareBuildReceiptCodec.Schema ||
            root.GetProperty("SessionId").GetString() != pinnedSession.SessionId ||
            root.GetProperty("SourceInputsDigest").GetString() != pinnedSession.SourceInputsDigest ||
            root.GetProperty("BindingsLockDigest").GetString() != pinnedSession.BindingsLockDigest ||
            root.GetProperty("targetDigest").GetString() != pinnedSession.HardwareTargetDigest ||
            root.GetProperty("toolchainDigest").GetString() != ToolchainDigest(pinnedSession.Toolchain) ||
            root.GetProperty("trust").GetString() !=
                "Stage observation; independent evidence must be checked separately.")
            throw new InvalidOperationException("CWO0815: Stage receipt/session linkage is invalid.");

        string profile = root.GetProperty("profile").GetString() ?? "";
        string terminal = root.GetProperty("terminalState").GetString() ?? "";
        if (profile is not ("candidate" or "accepted") ||
            terminal is not ("Blocked" or "UnqualifiedCandidate" or "AcceptedByCoordinator"))
            throw new InvalidOperationException("CWO0815: Unsupported receipt profile/terminal state.");

        JsonElement stageArray = root.GetProperty("stages");
        if (stageArray.ValueKind != JsonValueKind.Array ||
            stageArray.GetArrayLength() != OrderedStages.Length)
            throw new InvalidOperationException("CWO0815: Stage sequence does not match P08.");
        CompilationStageStatus[] statuses = new CompilationStageStatus[OrderedStages.Length];
        for (int i = 0; i < OrderedStages.Length; i++)
        {
            JsonElement stage = stageArray[i];
            if (!Exactly(stage, ["ordinal", "stage", "status", "message"]) ||
                stage.GetProperty("ordinal").GetInt32() != i ||
                stage.GetProperty("stage").GetString() != OrderedStages[i].ToString())
                throw new InvalidOperationException("CWO0815: Stage ordinal/name changed.");
            string statusValue = stage.GetProperty("status").GetString() ?? "";
            string message = stage.GetProperty("message").GetString() ?? "";
            if (!Enum.TryParse(statusValue, ignoreCase: false, out CompilationStageStatus parsed) ||
                !Enum.IsDefined(parsed) || message.Length is < 1 or > 8192)
                throw new InvalidOperationException("CWO0815: Stage status or explanation invalid.");
            statuses[i] = parsed;
        }

        if (profile == "candidate" &&
                statuses[(int)CompilationStage.EvidencePromotion] != CompilationStageStatus.NotRun ||
            terminal == "UnqualifiedCandidate" &&
                (profile != "candidate" ||
                 statuses[(int)CompilationStage.RtlEmission] != CompilationStageStatus.Completed) ||
            terminal == "AcceptedByCoordinator" &&
                (profile != "accepted" ||
                 statuses[(int)CompilationStage.IndependentVerification] != CompilationStageStatus.Completed ||
                 statuses[(int)CompilationStage.EvidencePromotion] != CompilationStageStatus.Completed))
            throw new InvalidOperationException("CWO0815: Terminal state contradicts stage observations.");

        JsonElement artifacts = root.GetProperty("artifacts");
        if (artifacts.ValueKind != JsonValueKind.Array || artifacts.GetArrayLength() > 128)
            throw new InvalidOperationException("CWO0815: Unbounded stage artifacts.");
        HashSet<string> uniquePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement artifact in artifacts.EnumerateArray())
        {
            if (!Exactly(artifact, ["Path", "Sha256"]))
                throw new InvalidOperationException("CWO0815: Invalid artifact record.");
            string path = artifact.GetProperty("Path").GetString() ?? "";
            string sha = artifact.GetProperty("Sha256").GetString() ?? "";
            if (string.IsNullOrWhiteSpace(path) || path.Length > 2048 || path.Contains('\\') ||
                Path.IsPathRooted(path) || !path.EndsWith(".sv", StringComparison.Ordinal) ||
                path.Split('/').Any(segment => segment is "" or "." or "..") ||
                !HardwareBuildSession.IsSha256(sha) || !uniquePaths.Add(path))
                throw new InvalidOperationException("CWO0815: Invalid or duplicate artifact identity.");
        }

        // The metadata contains hash assertions, not all original bytes, a
        // signed verifier attestation, or the source policy/options. Therefore
        // even an exact replay can never authorize skipping compilation or proof.
        List<string> invalidated = new List<string>();
        if (!string.Equals(pinnedSession.SourceInputsDigest, currentSourceInputsDigest, StringComparison.Ordinal))
            invalidated.Add("sourceInputs");
        if (!string.Equals(pinnedSession.BindingsLockDigest, currentBindingsLockDigest, StringComparison.Ordinal))
            invalidated.Add("bindingsLock");
        if (!string.Equals(pinnedSession.HardwareTargetDigest, currentTargetDigest, StringComparison.Ordinal))
            invalidated.Add("target");
        if (!string.Equals(ToolchainDigest(pinnedSession.Toolchain), ToolchainDigest(currentToolchain),
                StringComparison.Ordinal))
            invalidated.Add("toolchain");
        // Detect concurrent stage-file mutation before returning any observation.
        if (!File.Exists(receiptFile) ||
            (File.GetAttributes(receiptFile) & FileAttributes.ReparsePoint) != 0 ||
            !File.ReadAllBytes(receiptFile).AsSpan().SequenceEqual(observed))
            throw new InvalidOperationException("CWO0815: Stage receipt changed during inspection.");
        HardwareBuildSessionFactory.Recheck(pinnedSession);
        return new HardwareBuildReplayAssessment(
            HardwareBuildReplayAssessment.Schema,
            invalidated.Count > 0 ? HardwareBuildReplayStatus.InputsInvalidated :
                HardwareBuildReplayStatus.RequiresExecution,
            pinnedSession.SessionId, expectedStageReceiptSha256, profile, terminal,
            invalidated, OrderedStages.ToArray());
    }

    private static bool Exactly(JsonElement element, IReadOnlyList<string> properties) =>
        element.ValueKind == JsonValueKind.Object &&
        element.EnumerateObject().Select(p => p.Name).SequenceEqual(properties);

    private static string ToolchainDigest(HwToolchainIdentity toolchain) =>
        Hash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(toolchain)));

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
