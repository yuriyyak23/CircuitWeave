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
    public string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing compiler artifact pin: " + id);
}
