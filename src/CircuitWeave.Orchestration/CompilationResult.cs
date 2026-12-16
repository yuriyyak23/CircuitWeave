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
        if (Outcome != CompilerOutcome.CandidateOnly ||
            !HardwareBuildSession.IsSha256(RequestSha256) ||
            !HardwareBuildSession.IsSha256(SnapshotSha256) ||
            HwirSha256 is not { } digest || !HardwareBuildSession.IsSha256(digest) ||
            candidateSelector(Profile) is not { } candidate || candidate.HwirSha256 != digest)
            throw new InvalidDataException("Compilation result does not contain a pinned candidate design.");

        var design = candidate.OpenDesign();
        if (design.CanonicalDigest != digest)
            throw new InvalidDataException("Candidate design differs from its compilation result pin.");
        return design;
    }

    /// <summary>Open validated HWIR for inspection following a failed RTL emission.</summary>
    public HwValidatedDesign OpenPartialHwir(string expectedRequest, string expectedSnapshot)
    {
        if (Outcome != CompilerOutcome.BackendFailed || Invocation == Guid.Empty || ManifestSha256 is not null ||
            !HardwareBuildSession.IsSha256(expectedRequest) || !HardwareBuildSession.IsSha256(expectedSnapshot) ||
            RequestSha256 != expectedRequest || SnapshotSha256 != expectedSnapshot ||
            Artifacts.IsDefaultOrEmpty || Artifacts.Any(a => a.Id == "transition-rtl"))
            throw new InvalidDataException("Expected an unpublished backend failure for the admitted inputs.");
        var partial = Profile switch
        {
            ClockedCompilationOutcome { Outcome: CompilerOutcome.BackendFailed, Candidate: null,
                PartialHwir: { RtlSha256: null } value } => value,
            HardwareVariantResult { Candidate: null, PartialHwir: { RtlSha256: null } value } => value,
            _ => throw new InvalidDataException("The failed compilation has no isolated HWIR snapshot.")
        };
        var design = partial.OpenDesign();
        if (ArtifactSha("transition-design") != partial.HwirSha256 || HwirSha256 != partial.HwirSha256 ||
            design.CanonicalDigest != HwirSha256)
            throw new InvalidDataException("Partial HWIR differs from its compilation result.");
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
        if (ArtifactSha("transition-design") != candidate.HwirSha256 ||
            Artifacts.SingleOrDefault(a => a.Id == "transition-rtl")?.Sha256 != candidate.RtlSha256)
            throw new InvalidDataException("Clocked artifact pins differ from the domain result.");
        return (candidate, design);
    }

    public string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing compiler artifact pin: " + id);
}
