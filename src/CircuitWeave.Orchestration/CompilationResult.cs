using System.Collections.Immutable;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

public enum CompilerOutcome { Refused, NeedsContract, CandidateOnly }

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
