namespace CircuitWeave.Visualization;

public sealed record StudioExportOptions(string ProjectId, string Title)
{
    public bool IncludeStructuralGraph { get; init; }
    public string StructuralGraphFormat { get; init; } = StudioVisualizationSchemas.Graph;
    public string? StructuralGraphCanonicalHwirSha256 { get; init; }
}

/// <summary>
/// Files are relative, immutable payloads. The export is candidate-only,
/// irrespective of the compile pipeline's current status.
/// </summary>
public sealed record StudioExportBundle(
    StudioProjectManifest Project,
    StudioGraphSnapshot Graph,
    StudioSourceMap SourceMap,
    IReadOnlyDictionary<string, byte[]> Files);

public interface IStudioExportWriter
{
    Task WriteAsync(StudioExportBundle bundle, string outputDirectory,
        CancellationToken cancellationToken = default);
}

public sealed class StudioVisualizationException(string message) : IOException(message);

public interface IStudioSourceMapProvider
{
    StudioSourceMap Build(StudioGraphSnapshot snapshot);
}

/// <summary>Future extension when a verified backend provides explicit RTL signal identities.</summary>
public interface IStudioRtlSignalMapProvider
{
    StudioSourceMap LinkRtlSignals(
        StudioSourceMap sourceMap,
        IReadOnlyDictionary<string, string> verifiedNodeToRtlSignal,
        string independentEvidenceDigest);
}
