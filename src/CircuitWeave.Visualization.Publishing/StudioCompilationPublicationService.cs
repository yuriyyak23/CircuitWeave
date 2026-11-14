using CircuitWeave.Backend;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Real orchestration seam: invoke the existing coordinator once, and publish only a
/// returned validated HWIR candidate. A refusal before HWIR admission yields no
/// Studio project; the caller receives a typed refusal, not fabricated RTL.
/// </summary>
public sealed class StudioCompilationPublicationService(
    IHardwareCompilationCoordinator compiler,
    IStudioSnapshotPublisher publisher) : IStudioCompilationPublicationService
{
    public async Task<StudioCompilationPublicationResult> CompileAndPublishAsync(
        HardwareCompilationRequest request, string projectId, string title,
        string buildId, string workspaceRoot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        HardwareCompilationResult result = await compiler.CompileAsync(request, cancellationToken)
            .ConfigureAwait(false);
        if (result.ValidatedDesign is null)
            return new(result, null,
                "CWSP0101: Compiler refused before HWIR semantic validation; no Studio project published.");
        // A failed or partial backend cannot be treated as an accepted RTL producer.
        // The validated HWIR remains a candidate-only structural artifact.
        HardwareBackendResult? candidateRtl = result.CandidateRtl is { Accepted: true }
            ? result.CandidateRtl : null;
        StudioCompilerPublicationRequest publication = new StudioCompilerPublicationRequest(
            projectId, title, buildId, result.ValidatedDesign,
            request.Target, result.Stages, candidateRtl,
            SourceDigest: request.Source.SourceInputsDigest,
            BindingsLockDigest: request.BindingLock?.ManifestDigest);
        try
        {
            StudioPublicationReceipt receipt = await publisher.PublishAsync(publication, workspaceRoot,
                cancellationToken).ConfigureAwait(false);
            return new(result, receipt, null);
        }
        catch (StudioVisualizationException ex)
        {
            return new(result, null, "CWSP0102: " + ex.Message);
        }
    }
}
