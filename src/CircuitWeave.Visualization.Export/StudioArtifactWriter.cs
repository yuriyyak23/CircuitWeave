using System.Security.Cryptography;

namespace CircuitWeave.Visualization.Export;

/// <summary>
/// Save a candidate-only bundle into an existing empty output directory.
/// Never overwrite source files. Files are fixed names, with no commands or dynamic paths.
/// A write failure is cleaned up on a best-effort basis; this is not a transactional store.
/// </summary>
public sealed class StudioArtifactWriter : IStudioExportWriter
{
    private static readonly string[] AllowedNames =
    [
        "graph.dot", "graph.json", "hwir-preview.json",
        "source-map.json", "studio.project.json"
    ];

    public async Task WriteAsync(StudioExportBundle bundle, string outputDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(outputDirectory) ||
            !Path.IsPathFullyQualified(outputDirectory) ||
            !Directory.Exists(outputDirectory))
            throw new StudioVisualizationException("Output must be an existing absolute directory.");

        DirectoryInfo outputInfo = new DirectoryInfo(outputDirectory);
        if ((outputInfo.Attributes & FileAttributes.ReparsePoint) != 0 ||
            outputInfo.EnumerateFileSystemInfos().Any())
            throw new StudioVisualizationException("Output directory must be empty and must not be a link.");

        if (bundle.Files.Count != AllowedNames.Length ||
            AllowedNames.Any(name => !bundle.Files.ContainsKey(name)) ||
            bundle.Files.Values.Any(bytes => bytes is null))
            throw new StudioVisualizationException("Unexpected bundle file set.");

        // Check integrity *before* writing. The Writer does not trust caller-created bundles.
        foreach (StudioArtifactReference artifact in bundle.Project.Artifacts)
        {
            if (!bundle.Files.TryGetValue(artifact.RelativePath, out byte[]? bytes) ||
                artifact.Sha256 is null ||
                !string.Equals(artifact.Sha256,
                    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                    StringComparison.Ordinal) ||
                artifact.ByteLength != bytes.LongLength)
                throw new StudioVisualizationException("Artifact digest or byte length mismatch.");
        }

        List<string> written = new List<string>();
        try
        {
            foreach (string name in AllowedNames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = Path.Combine(outputInfo.FullName, name);
                // CreateNew prevents accidental overwrite even if the directory changes.
                await using FileStream stream = new FileStream(path, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 81920, useAsync: true);
                written.Add(path);
                await stream.WriteAsync(bundle.Files[name], cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            foreach (string path in written)
            {
                try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
