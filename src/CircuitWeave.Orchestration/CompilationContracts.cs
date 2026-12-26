using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.Orchestration.PassExecution.External;
using CircuitWeave.Verification;
using System.Text.Json.Serialization;

namespace CircuitWeave.Orchestration;

public enum CompilationStage
{
    BindingAuthorization,
    SymbolResolution,
    SourceAdmission,
    HardwareIrValidation,
    RtlEmission,
    IndependentVerification,
    EvidencePromotion
}
public enum CompilationStageStatus { NotRun, Completed, Refused }

public sealed record CompilationStageRecord(
    CompilationStage Stage,
    CompilationStageStatus Status,
    string Message);

/// <summary>
/// Input identity must be pinned independently. Manifest and Session are optional only
/// for candidate research: accepted compilation MUST have both, and a singleton lock
/// whose complete source closure can be independently re-derived on current v0.2 APIs.
/// The wider multi-binding lock needs a later serial integration adapter.
/// </summary>
public sealed record HardwareCompilationRequest(
    HardwareBindingEntry Binding,
    HardwareBindingsLock? BindingLock,
    HardwareSourceRequest Source,
    HwSourceClosure OwnedSourceClosure,
    HwTargetDescription Target,
    HardwareBackendOptions BackendOptions,
    string VerificationWorkspace,
    HardwareBindingsManifest? Manifest = null,
    HardwareBuildSession? Session = null)
{
    // Opt-in only. No second pass scheduler is introduced; the existing P09
    // executor is invoked inside the Core Coordinator at pre-emission S5.
    public HardwarePreEmissionOptimization? PreEmissionOptimization { get; init; }
}

/// <summary>A candidate-only external tool profile, never an accepted HWIR producer.</summary>
public sealed record HardwareExternalOptimizationStep(
    ExternalOptimizationCandidateExecutor Executor,
    IReadOnlyList<ExternalOptimizationSource> Sources,
    ExternalOptimizerPin Pin,
    string EmptyWorkspace,
    TimeSpan Timeout);

/// <summary>
/// Exact managed pass declarations and optional EXT16 candidate observation.
/// Pass options must carry bytes AND their SHA-256, not merely a declared hash.
/// </summary>
public sealed record HardwarePreEmissionOptimization(
    IReadOnlyList<ExecutableHardwareModulePass> Passes,
    HardwarePassRunOptions RunOptions,
    HardwarePassCacheConfiguration? Cache = null,
    HardwareExternalOptimizationStep? ExternalCandidate = null);

/// <summary>
/// Accepted is only true after externally attested RTL and the independent evidence
/// gate. CandidateRtl is never a proof; refusal never promotes a partial candidate.
/// </summary>
public sealed record HardwareCompilationResult(
    bool Accepted,
    IReadOnlyList<CompilationStageRecord> Stages,
    IReadOnlyList<HwDiagnostic> Diagnostics,
    HardwareBackendResult? CandidateRtl,
    VerificationLadderResult? Verification,
    HwValidatedDesign? ValidatedDesign = null)
{
    // Diagnostic identity only; never evidence of functional equivalence.
    public HardwarePassExecutionJournal? PassJournal { get; init; }
}

public enum HardwareCandidateStatus { Candidate, Refused }

/// <summary>
/// Research output is unqualified by construction. This type deliberately has no
/// Accepted flag, lock promotion, verification result or evidence authority.
/// </summary>
public sealed record HardwareCandidateResearchResult(
    HardwareCandidateStatus Status,
    IReadOnlyList<CompilationStageRecord> Stages,
    IReadOnlyList<HwDiagnostic> Diagnostics,
    HardwareBackendResult? CandidateRtl,
    HwValidatedDesign? ValidatedDesign)
{
    public HardwarePassExecutionJournal? PassJournal { get; init; }
    [JsonIgnore]
    public HardwarePassJournalInputSnapshot? PassJournalInputSnapshot { get; internal init; }
    public IReadOnlyList<ExternalOptimizationCandidate>? ExternalCandidates { get; init; }
}

/// <summary>Immutable in-process canonical input bytes captured before P09 callbacks.</summary>
public sealed class HardwarePassJournalInputSnapshot
{
    private readonly byte[] _canonicalBytes;
    private readonly byte[]? _postBytes;
    private readonly byte[]? _journalBytes;

    internal HardwarePassJournalInputSnapshot(ReadOnlySpan<byte> canonicalBytes,
        ReadOnlySpan<byte> postBytes = default, ReadOnlySpan<byte> journalBytes = default)
    {
        if (canonicalBytes.IsEmpty)
            throw new ArgumentException("Canonical input bytes are required.", nameof(canonicalBytes));
        _canonicalBytes = canonicalBytes.ToArray();
        _postBytes = postBytes.IsEmpty ? null : postBytes.ToArray();
        _journalBytes = journalBytes.IsEmpty ? null : journalBytes.ToArray();
    }

    public byte[] CopyCanonicalBytes() => (byte[])_canonicalBytes.Clone();
    public byte[] CopyPostCanonicalBytes() => _postBytes is null
        ? throw new InvalidOperationException("Post HWIR has not been captured.")
        : (byte[])_postBytes.Clone();
    public byte[] CopyJournalBytes() => _journalBytes is null
        ? throw new InvalidOperationException("Journal has not been captured.")
        : (byte[])_journalBytes.Clone();
}

public static class OrchestrationDiagnosticCodes
{
    public const string UnqualifiedCandidate = "CWO0800";
    public const string BindingDenied = "CWO0801";
    public const string LockMissingOrStale = "CWO0802";
    public const string SessionMismatch = "CWO0803";
    public const string ResolutionRefused = "CWO0804";
    public const string SourceRefused = "CWO0805";
    public const string HwirRefused = "CWO0806";
    public const string RtlRefused = "CWO0807";
    public const string VerificationRefused = "CWO0808";
    public const string EvidenceRefused = "CWO0809";
    public const string StageException = "CWO0810";
    public const string ToolTimeout = "CWO0811";
    public const string UnsupportedPolicy = "CWO0812";
    public const string OptimizationRefused = "CWO0813";
    public const string OptimizationUnproven = "CWO0814";
}

public interface IHardwareCompilationCoordinator
{
    Task<HardwareCompilationResult> CompileAsync(
        HardwareCompilationRequest request,
        CancellationToken cancellationToken = default);

    // A default refusal preserves compatibility with existing independently owned
    // IHardwareCompilationCoordinator adapters. It cannot accidentally route a
    // candidate request through CompileAsync or grant an accepted result.
    Task<HardwareCandidateResearchResult> ResearchCandidateAsync(
        HardwareCompilationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new HardwareCandidateResearchResult(
            HardwareCandidateStatus.Refused,
            Enum.GetValues<CompilationStage>().Select(stage =>
                new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                    "Adapter does not support candidate research; no evidence.")).ToArray(),
            [new HwDiagnostic(OrchestrationDiagnosticCodes.UnsupportedPolicy,
                HwDiagnosticSeverity.Error,
                "Candidate research is not implemented by this coordinator adapter.")],
            null, null));
    }
}
