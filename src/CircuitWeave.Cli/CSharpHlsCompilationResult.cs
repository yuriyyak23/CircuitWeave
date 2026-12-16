using System.Text.Json;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsScheduledRootBinding(string RootId,
    IReadOnlyList<HwPortContract> Inputs, HwPortContract Output);

internal sealed record CSharpHlsScheduledArchitecture(string ProblemDigest, long PeriodPicoseconds, HwTimingContract Timing,
    IReadOnlyList<ScheduleResourceCapacity> Resources,
    IReadOnlyList<CSharpHlsScheduledRootBinding> Roots, IReadOnlyList<ScheduleAssignment> Assignments);

internal sealed record CSharpHlsCompilationResult(
    StudioPublicationReceipt Publication, string RequestSha256, string SnapshotSha256,
    string HwirSha256, IReadOnlyList<StudioArtifactReference> Artifacts, CSharpHlsDesignIndexV1? Index)
{
    internal const string SchemaV1 = "circuitweave.csharp-hls-compilation-result/v1";

    internal string ArtifactSha(string id) =>
        Artifacts.SingleOrDefault(a => a.Id == id)?.Sha256 ??
        throw new InvalidDataException("Missing publication artifact pin: " + id);

    internal object ProvenancePointer(string schema, string artifactId)
    {
        var artifact = Artifacts.SingleOrDefault(a => a.Id == artifactId);
        if (artifact?.Kind != StudioArtifactKind.CandidateRunProvenance)
            throw new InvalidDataException("Missing publication provenance artifact: " + artifactId);
        return new { schema, artifactId, sha256 = artifact.Sha256 };
    }

    internal string SerializeV1(StudioCompilerPublicationRequest publication, CSharpHlsRequestV2 request,
        string profile, string producerImageSha256, string producerSourceSnapshotSha256,
        CSharpHlsScheduledArchitecture? scheduledArchitecture = null, JsonElement? producerReceipt = null)
    {
        var index = Index ?? throw new InvalidDataException("A versioned compilation result requires a design index.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = SchemaV1,
            status = "CandidateOnly", code = "CWHLS0000", profileId = profile,
            requestSha256 = RequestSha256, snapshotSha256 = SnapshotSha256,
            captureSha256 = request.CaptureSha256, companionSha256 = index.CompanionSha256,
            producerImageSha256, producerSourceSnapshotSha256,
            toolchain = request.Toolchain, policy = "NotEstablished", verification = "NotRun",
            independentlyVerified = false, publication = Publication.StableManifestPath,
            manifestSha256 = Publication.ManifestSha256, studioSnapshot = Publication.SnapshotDigest,
            publicationStatus = Publication.Status.ToString(), defaultRootId = index.DefaultRootId,
            hwirSha256 = HwirSha256, scheduleSha256 = Artifacts.SingleOrDefault(a => a.Id == "retained-schedule")?.Sha256,
            constraintsSha256 = Artifacts.SingleOrDefault(a => a.Id == "schedule-constraints")?.Sha256,
            scheduledArchitecture, producerReceipt,
            publicationEvidence = producerReceipt is null ? null : ProvenancePointer(
                CSharpHlsPublicationEvidenceCodecV3.Schema, CSharpHlsPublicationEvidenceCodecV3.ArtifactId),
            atomicReceipt = producerReceipt is null ? null : ProvenancePointer(
                CSharpHlsAtomicProducerReceiptCodecV5.Schema, CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId),
            roots = index.Roots.Select(r => new { r.RootId, r.Status, r.Code, r.SymbolIdentitySha256,
                r.DesignArtifactId, r.DesignArtifactSha256, r.RtlStatus, r.RtlArtifactId, r.RtlArtifactSha256 }),
            stages = publication.Stages.Select(s => new { stage = s.Stage.ToString(), status = s.Status.ToString(), s.Message }),
            artifacts = Artifacts.OrderBy(a => a.Id, StringComparer.Ordinal).Select(a =>
                new { a.Id, kind = a.Kind.ToString(), a.RelativePath, a.ByteLength, a.Sha256 })
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        // The CLI terminates the JSON record with a newline inside the stdout budget.
        if (bytes.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - Encoding.UTF8.GetByteCount(Environment.NewLine))
            throw new InvalidDataException("Compilation result exceeds 512 KiB.");
        return Encoding.UTF8.GetString(bytes);
    }
}

internal static class CSharpHlsPublicationService
{
    internal static Task<TResult> PublishAsync<TResult>(StudioCompilerPublicationRequest publication,
        string workspace, string requestSha256, string companionSha256, string hwirArtifactId, string hwirSha256,
        Func<CSharpHlsCompilationResult, TResult> prepare, CancellationToken token = default)
    {
        if (publication.SourceDigest is not { Length: 64 } snapshot ||
            requestSha256.Length != 64 || !requestSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Missing compilation identity.");
        var indexArtifact = publication.Supplements?.SingleOrDefault(a => a.Id == "csharp-hls-design-index");
        var index = indexArtifact is null ? null : CSharpHlsDesignIndexCodecV1.Parse(indexArtifact.Bytes);
        string? indexSha256 = indexArtifact is null ? null : CSharpHlsDesignIndexCodecV1.Sha256(indexArtifact.Bytes);
        return new StudioSnapshotPublisher().PublishWithResultAsync(publication, Path.GetFullPath(workspace),
            (receipt, artifacts) =>
            {
                var result = new CSharpHlsCompilationResult(receipt, requestSha256, snapshot, hwirSha256, artifacts, index);
                if (!string.Equals(result.ArtifactSha(hwirArtifactId), hwirSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Selected HWIR differs from the publication artifact.");
                if (index is not null && indexSha256 is not null)
                    VerifyIndex(result, index, indexSha256,
                        companionSha256, hwirArtifactId);
                return prepare(result);
            }, token);
    }

    private static void VerifyIndex(CSharpHlsCompilationResult result, CSharpHlsDesignIndexV1 index,
        string indexSha256, string companionSha256, string hwirArtifactId)
    {
        var selected = index.Roots.Single(r => r.RootId == index.DefaultRootId);
        if (index.SnapshotSha256 != result.SnapshotSha256 || index.CompanionSha256 != companionSha256 ||
            selected.DesignArtifactId != hwirArtifactId || selected.CanonicalHwirSha256 != result.HwirSha256)
            throw new InvalidDataException("Compilation result and published design index disagree.");
        var artifacts = result.Artifacts.ToDictionary(a => a.Id, StringComparer.Ordinal);
        bool Matches(string id, StudioArtifactKind kind, string? sha) =>
            artifacts.TryGetValue(id, out var artifact) && artifact.Kind == kind && artifact.Sha256 == sha;
        if (!Matches("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance, indexSha256))
            throw new InvalidDataException("Compilation result and published design index disagree.");
        foreach (var root in index.Roots)
        {
            if (root.DesignArtifactId is { } design && !Matches(design, StudioArtifactKind.HardwareIr, root.DesignArtifactSha256) ||
                root.RtlArtifactId is { } rtl && !Matches(rtl, StudioArtifactKind.SystemVerilog, root.RtlArtifactSha256))
                throw new InvalidDataException("Compilation result contains an unbound design or RTL artifact.");
        }
    }
}
