using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

// Keep the wire projection profile-specific until all consumers accept a common envelope.
internal sealed record CSharpHlsCompilationResult(
    StudioPublicationReceipt Publication, string RequestSha256, string SnapshotSha256,
    string HwirSha256, IReadOnlyList<StudioArtifactReference> Artifacts)
{
    internal string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing publication artifact pin: " + id);
}

internal static class CSharpHlsPublicationService
{
    internal static Task<TResult> PublishAsync<TResult>(StudioCompilerPublicationRequest publication,
        string workspace, string requestSha256, string hwirArtifactId, string hwirSha256,
        Func<CSharpHlsCompilationResult, TResult> prepare, CancellationToken token = default)
    {
        if (publication.SourceDigest is not { Length: 64 } snapshot ||
            requestSha256.Length != 64 || !requestSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Missing compilation identity.");
        return new StudioSnapshotPublisher().PublishWithResultAsync(publication, Path.GetFullPath(workspace),
            (receipt, artifacts) =>
            {
                var result = new CSharpHlsCompilationResult(receipt, requestSha256, snapshot, hwirSha256, artifacts);
                if (!string.Equals(result.ArtifactSha(hwirArtifactId), hwirSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Selected HWIR differs from the publication artifact.");
                return prepare(result);
            }, token);
    }
}
