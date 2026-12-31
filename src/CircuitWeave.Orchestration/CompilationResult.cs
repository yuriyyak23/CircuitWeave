using CircuitWeave.HWIR;
using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.Verification;

namespace CircuitWeave.Orchestration;

public enum CompilerOutcome { Refused, NeedsContract, CandidateOnly, Cancelled, BackendFailed }
public enum PublicationOutcome { NotRun, Committed, Failed, Cancelled, CommitUnknown }

public sealed class CompilerPublicationUnconfirmedException(string proposedManifestSha256,
    string? observedManifestSha256, Exception cause)
    : IOException("Publication pointer replacement could not be confirmed.", cause)
{
    public string ProposedManifestSha256 { get; } = proposedManifestSha256;
    public string? ObservedManifestSha256 { get; } = observedManifestSha256;
    /// <summary>Original manifest staging identity, when supplied by the publisher.</summary>
    public Guid? PublicationAttemptId { get; init; }
    /// <summary>With an attempt ID, null means the pointer was expected to be absent.</summary>
    public string? PredecessorManifestSha256 { get; init; }
}

/// <summary>Only the atomic publisher returning successfully establishes a committed result.</summary>
public sealed record CompilerPublication<T>(PublicationOutcome Outcome, T? Result, string? Failure)
{
    public CompilerPublicationUnconfirmedException? Unconfirmed { get; private init; }
    public static async Task<CompilerPublication<T>> CommitAsync(
        Func<CancellationToken, Task<T>> commit, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            T? committed = await commit(token).ConfigureAwait(false);
            // Cancellation cannot retract a completed atomic swap.
            return new(PublicationOutcome.Committed, committed, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(PublicationOutcome.Cancelled, default, null);
        }
        catch (CompilerPublicationUnconfirmedException ex)
        {
            return new(PublicationOutcome.CommitUnknown, default, ex.Message) { Unconfirmed = ex };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            return new(PublicationOutcome.Failed, default, ex.Message);
        }
    }
}

public sealed record CompilerArtifact(string Id, string Kind, string RelativePath, long ByteLength, string Sha256);

/// <summary>An unpublished scheduled stop. Stage keys are distinct from the
/// checkpoint address. Partial HWIR never carries a successful RTL artifact.</summary>
public sealed record CompilerStageResult(Guid Invocation, string RequestSha256, string SnapshotSha256,
    CompilerStep RequestedStage, CompilerOutcome Outcome, CompilerStageGraph Graph,
    string? CheckpointSha256, string? HwirSha256, string? RtlSha256, bool PartialHwir,
    ImmutableArray<CompilerArtifact> Artifacts, ImmutableArray<CompilationStageRecord> StageResults,
    ImmutableArray<HwDiagnostic> Diagnostics, FixedBindingReport? PhysicalBindings);

/// <summary>Publication is optional. A content digest identifies bytes, never verification or a run.</summary>
public sealed record CompilationResult<TProfile>(
    Guid Invocation, string RequestSha256, string SnapshotSha256, string? HwirSha256,
    CompilerOutcome Outcome, ImmutableArray<HwDiagnostic> Diagnostics,
    ImmutableArray<CompilationStageRecord> Stages, ImmutableArray<CompilerArtifact> Artifacts,
    string? ManifestSha256, TProfile Profile)
{
    // Keep the compiler-issued envelope private and off the wire. A public record copy
    // must not be able to relabel an already materialized candidate for another run.
    private CompilationResult<TProfile>? Issued { get; init; }

    private byte[]? RootBytes { get; init; }

    internal CompilationResult<TProfile> BindResult(byte[]? rootBytes = null) =>
        this with { Issued = this, RootBytes = rootBytes };

    /// <summary>Copy the exact admitted scalar root for a design set without serializing mutable projections again.</summary>
    public (byte[] Bytes, string Sha256) CopyRootArtifact(string expectedRequest, string expectedSnapshot)
    {
        RequireIssuedResult();
        if (Profile is not HardwareRootCompilation { Outcome: CompilerOutcome.CandidateOnly } ||
            Outcome != CompilerOutcome.CandidateOnly || Invocation == Guid.Empty || ManifestSha256 is not null ||
            RequestSha256 != expectedRequest || SnapshotSha256 != expectedSnapshot ||
            !HardwareBuildSession.IsSha256(expectedRequest) || !HardwareBuildSession.IsSha256(expectedSnapshot) ||
            RootBytes is not { Length: > 0 } bytes || HwirSha256 is not { } digest ||
            Artifacts is not [var artifact] ||
            artifact != new CompilerArtifact("root-design", "HardwareIr", "root.hwir.json", bytes.Length, digest))
            throw new InvalidDataException("Expected a complete scalar root for the admitted request and snapshot.");
        return ((byte[])bytes.Clone(), digest);
    }

    /// <summary>Validate a requested stage stop independently of checkpoint availability.</summary>
    public void RequireStageStop(CompilerStep expected, string request, string snapshot, bool requireCheckpoint)
    {
        RequireIssuedResult();
        if (Profile is not HardwareVariantResult variant || variant.StopAfter != expected ||
            variant.Stages.Keys.IsDefaultOrEmpty || variant.Stages.Keys[^1].Step != expected ||
            Outcome != CompilerOutcome.CandidateOnly || Invocation == Guid.Empty || ManifestSha256 is not null ||
            request != RequestSha256 || snapshot != SnapshotSha256 || variant.PartialHwir is not null ||
            requireCheckpoint && !HardwareBuildSession.IsSha256(variant.CheckpointSha256) ||
            (expected >= CompilerStep.Schedule) != (variant.Certificate is not null) ||
            (expected >= CompilerStep.Hwir) != (variant.Candidate is not null) ||
            (expected == CompilerStep.Rtl) != (variant.Candidate?.RtlSha256 is not null) ||
            HwirSha256 != variant.Candidate?.HwirSha256)
            throw new InvalidDataException("Stage result differs from the requested stop or admitted inputs.");
        if (variant.Candidate is { } candidate) RequireClockedEvidence(candidate);
        else if (!Artifacts.IsEmpty) throw new InvalidDataException("Unexpected artifacts before HWIR.");
    }

    public CompilerStageResult OpenStageResult(CompilerStep expected, string request, string snapshot,
        bool requireCheckpoint = false)
    {
        RequireIssuedResult();
        if (Profile is not HardwareVariantResult variant || variant.StopAfter != expected ||
            expected is not (CompilerStep.Bir or CompilerStep.Architecture or CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl) ||
            Invocation == Guid.Empty || ManifestSha256 is not null || RequestSha256 != request || SnapshotSha256 != snapshot ||
            !HardwareBuildSession.IsSha256(request) || !HardwareBuildSession.IsSha256(snapshot))
            throw new InvalidDataException("Stage response differs from the admitted execution.");
        switch (Outcome)
        {
            case CompilerOutcome.CandidateOnly:
                RequireStageStop(expected, request, snapshot, requireCheckpoint);
                break;
            case CompilerOutcome.BackendFailed when expected == CompilerStep.Rtl &&
                variant.Stages.Keys is [.., { Step: CompilerStep.Hwir }] &&
                (!requireCheckpoint || HardwareBuildSession.IsSha256(variant.CheckpointSha256)):
                _ = OpenPartialHwir(request, snapshot);
                break;
            case CompilerOutcome.Refused when Artifacts.IsEmpty && HwirSha256 is null &&
                variant.Candidate is null && variant.PartialHwir is null:
                break;
            default:
                throw new InvalidDataException("Inconsistent terminal stage evidence.");
        }
        return new(Invocation, request, snapshot, expected, Outcome, variant.Stages,
            variant.CheckpointSha256, HwirSha256, variant.Candidate?.RtlSha256,
            Outcome == CompilerOutcome.BackendFailed, Artifacts, Stages, Diagnostics, variant.PhysicalBindings);
    }

    private void RequireIssuedResult()
    {
        if (Issued is not { } original || original.Invocation != Invocation ||
            original.RequestSha256 != RequestSha256 || original.SnapshotSha256 != SnapshotSha256 ||
            original.HwirSha256 != HwirSha256 || original.Outcome != Outcome ||
            original.Diagnostics != Diagnostics || original.Stages != Stages ||
            original.Artifacts != Artifacts || original.ManifestSha256 != ManifestSha256 ||
            !ReferenceEquals(original.Profile, Profile))
            throw new InvalidDataException("Compilation result differs from the compiler-issued run.");
    }

    /// <summary>Returns a detached, validated design only for a complete candidate compilation.</summary>
    public HwValidatedDesign RequireCandidateDesign(Func<TProfile, ClockedCandidate?> candidateSelector)
    {
        ArgumentNullException.ThrowIfNull(candidateSelector);
        RequireIssuedResult();
        if (Invocation == Guid.Empty || Outcome != CompilerOutcome.CandidateOnly ||
            !HardwareBuildSession.IsSha256(RequestSha256) ||
            !HardwareBuildSession.IsSha256(SnapshotSha256) ||
            HwirSha256 is not { } digest || !HardwareBuildSession.IsSha256(digest) ||
            Diagnostics.IsDefault || Diagnostics.Any(d => d is null || d.Severity == HwDiagnosticSeverity.Error) ||
            candidateSelector(Profile) is not { } candidate || candidate.HwirSha256 != digest ||
            !ReferenceEquals(candidate, Profile switch
            {
                ClockedCompilationOutcome clocked => clocked.Candidate,
                HardwareVariantResult variant => variant.Candidate,
                _ => null
            }))
            throw new InvalidDataException("Compilation result does not contain a pinned candidate design.");

        return candidate.OpenPinnedDesign(digest);
    }

    /// <summary>Open validated HWIR for inspection following a failed RTL emission.</summary>
    public HwValidatedDesign OpenPartialHwir(string expectedRequest, string expectedSnapshot)
    {
        RequireIssuedResult();
        if (Outcome != CompilerOutcome.BackendFailed || Invocation == Guid.Empty || ManifestSha256 is not null ||
            !HardwareBuildSession.IsSha256(expectedRequest) || !HardwareBuildSession.IsSha256(expectedSnapshot) ||
            RequestSha256 != expectedRequest || SnapshotSha256 != expectedSnapshot ||
            Artifacts.IsDefaultOrEmpty)
            throw new InvalidDataException("Expected an unpublished backend failure for the admitted inputs.");
        ClockedCandidate partial = Profile switch
        {
            ClockedCompilationOutcome { Outcome: CompilerOutcome.BackendFailed, Candidate: null,
                PartialHwir: { RtlSha256: null } value } => value,
            HardwareVariantResult { Candidate: null, PartialHwir: { RtlSha256: null } value } => value,
            _ => throw new InvalidDataException("The failed compilation has no isolated HWIR snapshot.")
        };
        RequireClockedEvidence(partial);
        if (HwirSha256 != partial.HwirSha256)
            throw new InvalidDataException("Partial HWIR differs from its compilation result.");
        HwValidatedDesign design = partial.OpenPinnedDesign(partial.HwirSha256);
        RequireRamLineage(partial, design);
        return design;
    }

    /// <summary>Open the issued clocked candidate for bounded edge evaluation before publication.</summary>
    public ClockedStateEvaluator OpenStateEvaluator(Guid expectedInvocation, string expectedRequest,
        string expectedSnapshot, string expectedHwir, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (expectedInvocation == Guid.Empty || Invocation != expectedInvocation || HwirSha256 != expectedHwir)
            throw new InvalidDataException("Clocked invocation or HWIR pin differs from the issued result.");
        var (candidate, _) = OpenClockedPublication(expectedRequest, expectedSnapshot);
        return ClockedStateEvaluator.Open(candidate.CopyHwir(), expectedHwir, token);
    }

    /// <summary>Bind an unpublished clocked result to its intended request before staging any files.</summary>
    public (ClockedCandidate Candidate, HwValidatedDesign Design) OpenClockedPublication(
        string expectedRequest, string expectedSnapshot)
    {
        if (Invocation == Guid.Empty || ManifestSha256 is not null || RequestSha256 != expectedRequest ||
            SnapshotSha256 != expectedSnapshot || Artifacts.IsDefaultOrEmpty)
            throw new InvalidDataException("Expected an unpublished result of the admitted request and snapshot.");
        ClockedCandidate candidate = Profile switch
        {
            ClockedCompilationOutcome { Outcome: CompilerOutcome.CandidateOnly, PartialHwir: null, Candidate: { } value } => value,
            HardwareVariantResult { StopAfter: null, PartialHwir: null, Candidate: { } value } => value,
            _ => throw new InvalidDataException("Missing clocked publication candidate.")
        };
        HwValidatedDesign design = RequireCandidateDesign(_ => candidate);
        RequireClockedEvidence(candidate);
        RequireRamLineage(candidate, design);
        return (candidate, design);
    }

    // Scalar FSMs have no memory witness. Once any RAM metadata is present the
    // complete reset image, physical schedule and control binding must agree.
    private void RequireRamLineage(ClockedCandidate candidate, HwValidatedDesign design)
    {
        if (Profile is not ClockedCompilationOutcome ram ||
            ram.Allocation is null && ram.LoopBound is null && ram.Execution is null && ram.RamArchitecture is null)
            return;
        if (ram.Allocation is not { } plan || this is not CompilationResult<ClockedCompilationOutcome> result)
            throw new InvalidDataException("Incomplete RAM physical lineage.");
        _ = RamControlBinding.RequireExact(result, design, candidate, plan);
    }

    private void RequireClockedEvidence(ClockedCandidate candidate)
    {
        // Match the complete inventory, including lengths, before transferring publication authority.
        bool rtl = candidate.RtlSha256 is not null;
        if (Artifacts.Length != (rtl ? 2 : 1) ||
            !Artifacts.Contains(new CompilerArtifact("transition-design", "HardwareIr", "transition.hwir.json",
                candidate.HwirLength, candidate.HwirSha256)) ||
            rtl && !Artifacts.Contains(new CompilerArtifact("transition-rtl", "SystemVerilog", "transition.sv",
                candidate.RtlLength, candidate.RtlSha256!)))
            throw new InvalidDataException("Clocked artifact inventory differs from the domain result.");

        bool failedEmission = Outcome == CompilerOutcome.BackendFailed;
        CompilationStage[] stages = Enum.GetValues<CompilationStage>();
        if (Stages.IsDefault || Stages.Length != stages.Length || Stages.Any(s => s is null) ||
            !Stages.Select(s => s.Stage).SequenceEqual(stages) ||
            Stages[(int)CompilationStage.SourceAdmission].Status != CompilationStageStatus.Completed ||
            Stages[(int)CompilationStage.HardwareIrValidation].Status != CompilationStageStatus.Completed ||
            Stages[(int)CompilationStage.RtlEmission].Status !=
                (failedEmission ? CompilationStageStatus.Refused : rtl ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun) ||
            Stages[(int)CompilationStage.IndependentVerification].Status != CompilationStageStatus.NotRun ||
            Stages[(int)CompilationStage.EvidencePromotion].Status != CompilationStageStatus.NotRun ||
            Stages.Any(s => s.Stage != CompilationStage.RtlEmission &&
                s.Status is not (CompilationStageStatus.Completed or CompilationStageStatus.NotRun)))
            throw new InvalidDataException("Clocked stage claims differ from the retained artifacts.");
    }

    public string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing compiler artifact pin: " + id);
}
