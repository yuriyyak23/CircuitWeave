using CircuitWeave.HWIR;
using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

public enum CompilerOutcome { Refused, NeedsContract, CandidateOnly, Cancelled, BackendFailed }
public enum PublicationOutcome { NotRun, Committed, Failed, Cancelled }

/// <summary>Only the atomic publisher returning successfully establishes a committed result.</summary>
public sealed record CompilerPublication<T>(PublicationOutcome Outcome, T? Result, string? Failure)
{
    public static async Task<CompilerPublication<T>> CommitAsync(
        Func<CancellationToken, Task<T>> commit, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var committed = await commit(token).ConfigureAwait(false);
            // Cancellation cannot retract a completed atomic swap.
            return new(PublicationOutcome.Committed, committed, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(PublicationOutcome.Cancelled, default, null);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            return new(PublicationOutcome.Failed, default, ex.Message);
        }
    }
}

public sealed record CompilerArtifact(string Id, string Kind, string RelativePath, long ByteLength, string Sha256);

/// <summary>Publication is optional. A content digest identifies bytes, never verification or a run.</summary>
public sealed record CompilationResult<TProfile>(
    Guid Invocation, string RequestSha256, string SnapshotSha256, string? HwirSha256,
    CompilerOutcome Outcome, ImmutableArray<HwDiagnostic> Diagnostics,
    ImmutableArray<CompilationStageRecord> Stages, ImmutableArray<CompilerArtifact> Artifacts,
    string? ManifestSha256, TProfile Profile)
{
    /// <summary>Returns a detached, validated design only for a complete candidate compilation.</summary>
    public HwValidatedDesign RequireCandidateDesign(Func<TProfile, ClockedCandidate?> candidateSelector)
    {
        ArgumentNullException.ThrowIfNull(candidateSelector);
        if (Invocation == Guid.Empty || Outcome != CompilerOutcome.CandidateOnly ||
            !HardwareBuildSession.IsSha256(RequestSha256) ||
            !HardwareBuildSession.IsSha256(SnapshotSha256) ||
            HwirSha256 is not { } digest || !HardwareBuildSession.IsSha256(digest) ||
            candidateSelector(Profile) is not { } candidate || candidate.HwirSha256 != digest)
            throw new InvalidDataException("Compilation result does not contain a pinned candidate design.");

        return candidate.OpenPinnedDesign(digest);
    }

    /// <summary>Open validated HWIR for inspection following a failed RTL emission.</summary>
    public HwValidatedDesign OpenPartialHwir(string expectedRequest, string expectedSnapshot)
    {
        if (Outcome != CompilerOutcome.BackendFailed || Invocation == Guid.Empty || ManifestSha256 is not null ||
            !HardwareBuildSession.IsSha256(expectedRequest) || !HardwareBuildSession.IsSha256(expectedSnapshot) ||
            RequestSha256 != expectedRequest || SnapshotSha256 != expectedSnapshot ||
            Artifacts.IsDefaultOrEmpty)
            throw new InvalidDataException("Expected an unpublished backend failure for the admitted inputs.");
        var partial = Profile switch
        {
            ClockedCompilationOutcome { Outcome: CompilerOutcome.BackendFailed, Candidate: null,
                PartialHwir: { RtlSha256: null } value } => value,
            HardwareVariantResult { Candidate: null, PartialHwir: { RtlSha256: null } value } => value,
            _ => throw new InvalidDataException("The failed compilation has no isolated HWIR snapshot.")
        };
        RequireClockedEvidence(partial);
        if (HwirSha256 != partial.HwirSha256)
            throw new InvalidDataException("Partial HWIR differs from its compilation result.");
        var design = partial.OpenPinnedDesign(partial.HwirSha256);
        RequireRamLineage(partial, design);
        return design;
    }

    /// <summary>Bind an unpublished clocked result to its intended request before staging any files.</summary>
    public (ClockedCandidate Candidate, HwValidatedDesign Design) OpenClockedPublication(
        string expectedRequest, string expectedSnapshot)
    {
        if (Invocation == Guid.Empty || ManifestSha256 is not null || RequestSha256 != expectedRequest ||
            SnapshotSha256 != expectedSnapshot || Artifacts.IsDefaultOrEmpty)
            throw new InvalidDataException("Expected an unpublished result of the admitted request and snapshot.");
        var candidate = Profile switch
        {
            ClockedCompilationOutcome { Outcome: CompilerOutcome.CandidateOnly, PartialHwir: null, Candidate: { } value } => value,
            HardwareVariantResult { PartialHwir: null, Candidate: { } value } => value,
            _ => throw new InvalidDataException("Missing clocked publication candidate.")
        };
        var design = RequireCandidateDesign(_ => candidate);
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

        var stages = Enum.GetValues<CompilationStage>();
        if (Stages.IsDefault || Stages.Length != stages.Length || Stages.Any(s => s is null) ||
            !Stages.Select(s => s.Stage).SequenceEqual(stages) ||
            Stages[(int)CompilationStage.SourceAdmission].Status != CompilationStageStatus.Completed ||
            Stages[(int)CompilationStage.HardwareIrValidation].Status != CompilationStageStatus.Completed ||
            Stages[(int)CompilationStage.RtlEmission].Status !=
                (rtl ? CompilationStageStatus.Completed : CompilationStageStatus.NotRun) ||
            Stages[(int)CompilationStage.IndependentVerification].Status != CompilationStageStatus.NotRun ||
            Stages[(int)CompilationStage.EvidencePromotion].Status != CompilationStageStatus.NotRun ||
            Stages.Any(s => s.Status is not (CompilationStageStatus.Completed or CompilationStageStatus.NotRun)))
            throw new InvalidDataException("Clocked stage claims differ from the retained artifacts.");
    }

    public string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing compiler artifact pin: " + id);
}
