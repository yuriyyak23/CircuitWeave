using CircuitWeave.HWIR;

namespace CircuitWeave.Visualization.Export;

public interface IHardwareGraphProjector
{
    StudioGraphSnapshot Project(HwDesign design, string projectId, string title);

    StudioGraphSnapshot Project(HwDesign design, string projectId, string title, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        StudioGraphSnapshot graph = Project(design, projectId, title);
        token.ThrowIfCancellationRequested();
        return graph;
    }
}

public interface IStudioArtifactBundleExporter
{
    StudioExportBundle Export(HwDesign design, StudioExportOptions options,
        CancellationToken cancellationToken = default);
}

public interface IStudioDotExporter
{
    string Render(StudioGraphSnapshot graph);
}

public interface IStudioHwirPreviewSerializer
{
    byte[] Serialize(HwDesign design);
}

/// <summary>
/// Only exports structural projections and unverified candidates.
/// The importer/validator/verification ladder remain authoritative.
/// </summary>
public sealed record StudioExportPolicy(int MaxNodes = 100_000, int MaxArtifactsBytes = 32 * 1024 * 1024);
