using System.Text.RegularExpressions;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Fail-closed recording of explicit backend mapping proposals. Does not resolve
/// names by convention, does not read verification reports, cannot mint an attestation.
/// </summary>
public static class StudioMappingCandidates
{
    public static StudioRtlMappingCandidateSet Create(
        string buildId, IReadOnlyList<StudioRtlMappingCandidate> mappings)
    {
        if (!ValidName(buildId) || mappings is null ||
            mappings.Count is < 1 or > 100_000)
            throw new StudioVisualizationException(
                "CWSP1304: Invalid mapping candidate build or count.");
        HashSet<string> nodeInstances = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> destinations = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioRtlMappingCandidate? m in mappings)
        {
            if (m is null || !ValidGraphId(m.GraphNodeId) ||
                !ValidInstancePath(m.InstancePath) ||
                !ValidName(m.RtlModule) || !ValidName(m.RtlSignal) ||
                !Digest(m.SourceSymbolDigest) || !Digest(m.HwirDigest) ||
                !Digest(m.RtlDigest) || !Digest(m.TargetDigest) || !Digest(m.ToolchainDigest) ||
                m.BitLow is < 0 || m.BitHigh is < 0 ||
                m.BitHigh.HasValue != m.BitLow.HasValue ||
                m.BitHigh < m.BitLow ||
                m.BitHigh > 1_048_575 ||
                m.EvidenceScope != "candidateUnqualified" ||
                (m.RtlFilePath is not null && !ValidBackendPath(m.RtlFilePath)) ||
                !nodeInstances.Add(m.InstancePath + "\n" + m.GraphNodeId) ||
                !destinations.Add(m.InstancePath + "\n" + m.RtlModule +
                    "\n" + m.RtlSignal + "\n" + m.BitLow + ":" + m.BitHigh))
                throw new StudioVisualizationException(
                    "CWSP1305: Duplicate or unqualified node/instance/RTL mapping.");
        }
        return new(StudioPublishingSchemas.MappingCandidate, buildId, "unqualified",
            mappings.OrderBy(x => x.InstancePath, StringComparer.Ordinal)
                .ThenBy(x => x.GraphNodeId, StringComparer.Ordinal)
                .ThenBy(x => x.RtlSignal, StringComparer.Ordinal).ToArray());
    }

    private static bool ValidName(string? name) =>
        name is { Length: >= 1 and <= 128 } &&
        (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$' or '-');

    private static bool ValidGraphId(string? id) =>
        id is { Length: >= 1 and <= 256 } &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or ':' or '/');

    private static bool ValidBackendPath(string path) =>
        path.Length <= 256 && !Path.IsPathRooted(path) &&
        !path.Contains((char)92) && 
        path.Split('/').All(s => s.Length > 0 && s != "." && s != ".." &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'));

    private static bool Digest(string? text) =>
        text is { Length: 64 } && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool ValidInstancePath(string? path) =>
        path is { Length: >= 2 and <= 256 } && path[0] == '/' &&
        path.Split('/').Skip(1).All(segment =>
            segment.Length is >= 1 and <= 64 &&
            segment is not ("." or "..") &&
            segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'));

}

/// <summary>
/// Always refuses unqualified mapping promotion. This public SPI was accidentally
/// removed by post-merge edits while the existing Studio smoke still references it.
/// Do not replace with shape-only or digest-only evidence acceptance.
/// </summary>
public sealed class UnqualifiedStudioMappingVerifier : IStudioMappingAttestationVerifier
{
    public bool IsIndependentlyAttested(
        StudioRtlMappingCandidateSet candidate, string independentEvidenceArtifactPath) => false;
}
