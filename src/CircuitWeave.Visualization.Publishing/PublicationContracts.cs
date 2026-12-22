using System.Security.Cryptography;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>Only a candidate publication. It cannot certify C#↔RTL or advance binding status.</summary>
public sealed record StudioCompilerPublicationRequest(
    string ProjectId,
    string Title,
    string BuildId,
    HwValidatedDesign ValidatedDesign,
    HwTargetDescription Target,
    IReadOnlyList<CompilationStageRecord> Stages,
    HardwareBackendResult? Backend = null,
    IReadOnlyList<StudioSupplementArtifact>? Supplements = null,
    string? SourceDigest = null,
    string? BindingsLockDigest = null,
    StudioRtlMappingCandidateSet? MappingCandidates = null,
    string? ExpectedManifestSha256 = null,
    bool RequireMissingManifest = false)
{
    public bool IncludeStructuralGraph { get; init; }
    public string StructuralGraphFormat { get; init; } = StudioVisualizationSchemas.Graph;
    public string? StructuralGraphRootArtifactId { get; init; }

    /// <summary>Prepares both channel declaration artifacts for an opt-in Graph v2
    /// publication using the caller's independently obtained source intent pin.</summary>
    public StudioCompilerPublicationRequest WithPinnedChannelIntent(ReadOnlySpan<byte> sourceIntent,
        string sourceIntentSha256, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!IncludeStructuralGraph || StructuralGraphFormat != StudioVisualizationSchemas.GraphV2 ||
            StructuralGraphRootArtifactId is not { Length: > 0 } rootId)
            throw new InvalidDataException("Channel declarations require a retained canonical Graph v2 root.");

        StudioSupplementArtifact[] existing = Supplements?.ToArray() ?? [];
        StudioSupplementArtifact[] roots = existing.Where(item => item.Id == rootId).Take(2).ToArray();
        if (roots is not [{ Kind: StudioArtifactKind.HardwareIr, Unindexed: false } root] ||
            root.Sha256 != Convert.ToHexStringLower(SHA256.HashData(root.Bytes)) ||
            !root.Bytes.AsSpan().SequenceEqual(new CanonicalHwirSerializer().Serialize(ValidatedDesign)))
            throw new InvalidDataException("Channel declarations require the exact retained HWIR bytes.");

        (byte[] source, byte[] sidecar) = HwirStudioHierarchyProjection.ProjectDeclaredChannels(
            ValidatedDesign.Design, sourceIntent, sourceIntentSha256, token);
        StudioSupplementArtifact sourceArtifact = Document("csharp-hls-sequential-intent", source);
        StudioSupplementArtifact sidecarArtifact = Document("csharp-hls-channel-intent", sidecar);
        foreach (var artifact in new[] { sourceArtifact, sidecarArtifact })
            if (existing.Any(item => string.Equals(item.Id, artifact.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.FileName, artifact.FileName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Channel declaration artifact already exists.");

        token.ThrowIfCancellationRequested();
        return this with { Supplements = [.. existing, sourceArtifact, sidecarArtifact] };

        static StudioSupplementArtifact Document(string id, byte[] bytes) =>
            new(id, StudioArtifactKind.CandidateRunProvenance, id + ".json", bytes,
                Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }
}

/// <summary>
/// Artifact bytes supplied by an *already run* external tool or verification stage.
/// A user-controlled file or tool exit code does not establish independent proof.
/// </summary>
public sealed record StudioSupplementArtifact(
    string Id, StudioArtifactKind Kind, string FileName, byte[] Bytes, string Sha256,
    bool Unindexed = false);

/// <summary>
 /// Raw, already captured report bytes. Tool claims are recorded as untrusted facts,
 /// never executed or accepted as proof; original paths are relative source identities.
 /// </summary>
public sealed record StudioCandidateRawReport(
    string Id, string OriginalRelativePath, byte[] Bytes, string Sha256,
    string ToolId, string ToolVersion, string ToolBinarySha256);

public enum StudioPublicationStatus { CandidateOnly, Blocked, Refused }

public sealed record StudioCompilationStageView(
    string Stage, string Status, string Message);

public sealed record StudioBuildState(
    string SchemaVersion, string ProjectId, string BuildId, StudioPublicationStatus Status,
    string HwirDigest, string? SourceDigest, string? BindingsLockDigest,
    string TargetName, string TargetFamily, string BackendId,
    string? ToolchainDigest, IReadOnlyList<StudioCompilationStageView> Stages,
    string Notice);

public sealed record StudioPublicationReceipt(
    string StableManifestPath, string SnapshotDirectory, string SnapshotDigest,
    string ManifestSha256, bool ReusedSnapshot, StudioPublicationStatus Status);

public interface IStudioSnapshotPublisher
{
    Task<StudioPublicationReceipt> PublishAsync(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The coordinator is a real compiler interface. If it refuses before HWIR validation,
/// no misleading Studio project may be published.
/// </summary>
public interface IStudioCompilationPublicationService
{
    Task<StudioCompilationPublicationResult> CompileAndPublishAsync(
        HardwareCompilationRequest request, string projectId, string title,
        string buildId, string workspaceRoot, CancellationToken cancellationToken = default);

    /// <summary>Research path only: no binding promotion, verification or accepted RTL.</summary>
    Task<StudioCandidatePublicationResult> ResearchAndPublishCandidateAsync(
        HardwareCompilationRequest request, string projectId, string title,
        string buildId, string workspaceRoot,
        IReadOnlyList<StudioCandidateRawReport>? rawReports = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new StudioCandidatePublicationResult(null, null,
            "CWSP0104: This publication service does not support candidate research."));
}

public sealed record StudioCandidatePublicationResult(
    HardwareCandidateResearchResult? Research, StudioPublicationReceipt? Publication,
    string? PublicationRefusal);

public sealed record StudioCompilationPublicationResult(
    HardwareCompilationResult Compilation, StudioPublicationReceipt? Publication,
    string? PublicationRefusal);

public static class StudioPublishingSchemas
{
    public const string BuildState = "cwstudio.build-state/v1";
    public const string MappingCandidate = "cwstudio.rtl-mapping-candidate/v1";
    public const string ProducerProvenance = "cwstudio.producer-provenance/v1";
}

/// <summary>Provenance proposal, NOT a trustworthy source→RTL attestation.</summary>
public sealed record StudioRtlMappingCandidate(
    string GraphNodeId, string InstancePath, string RtlModule, string RtlSignal,
    string SourceSymbolDigest, string HwirDigest, string RtlDigest,
    string TargetDigest, string ToolchainDigest, int? BitLow = null, int? BitHigh = null,
    string? RtlFilePath = null, string EvidenceScope = "candidateUnqualified");

public sealed record StudioRtlMappingCandidateSet(
    string SchemaVersion, string BuildId, string Disposition,
    IReadOnlyList<StudioRtlMappingCandidate> Mappings);

public interface IStudioMappingAttestationVerifier
{
    bool IsIndependentlyAttested(StudioRtlMappingCandidateSet candidate,
        string independentEvidenceArtifactPath);
}
