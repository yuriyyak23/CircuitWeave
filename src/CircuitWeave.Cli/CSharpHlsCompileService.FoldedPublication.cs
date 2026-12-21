using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal sealed record FoldedRtlProfileResult() : HlsProfileResult("ram-folded-publication/v1");

public sealed partial class CSharpHlsCompileService
{
    private Task<CSharpHlsCompileResponse> PublishFoldedRtlAsync(RamWritebackCandidate written,
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed, string requestSha256,
        string image, string source, string workspace, IReadOnlyList<StudioSupplementArtifact> captureSupplements,
        string? expectedManifestSha256, bool requireMissingManifest)
    {
        _token.ThrowIfCancellationRequested();
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static string HashContract(string domain, object value) =>
            Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { Contract = "cw/compiler-stage/v1", Domain = domain, Value = value })));

        if (requireMissingManifest == (expectedManifestSha256 is not null) ||
            expectedManifestSha256 is not null && !Pin(expectedManifestSha256) ||
            parsed.RamTransition is null || parsed.Inputs is null ||
            !Pin(requestSha256) || !Pin(parsed.SnapshotDigest) || !Pin(image) || !Pin(source) ||
            written.FoldedRtlReplayIdentity is not { } identity ||
            written.FoldedRtlCompilation is not { } compilation ||
            written.Result.Outcome != CompilerOutcome.CandidateOnly ||
            !ReferenceEquals(compilation.Profile, written.Result) ||
            identity.Invocation == Guid.Empty || identity.Invocation != written.Invocation ||
            compilation.Invocation != identity.Invocation ||
            identity.RequestSha256 != requestSha256 || written.RequestSha256 != requestSha256 ||
            identity.SnapshotSha256 != parsed.SnapshotDigest || written.SnapshotSha256 != parsed.SnapshotDigest ||
            compilation.RequestSha256 != requestSha256 || compilation.SnapshotSha256 != parsed.SnapshotDigest ||
            identity.BirSha256 != written.Plan.BirSha256 ||
            identity.ParentArchitectureSha256 != written.Plan.ParentArchitectureSha256 ||
            identity.ParentCheckpointSha256 != written.Plan.ParentCheckpointSha256 ||
            identity.ParentHwirSha256 != written.Plan.ParentHwirSha256 ||
            identity.PlanSha256 != written.PlanSha256 ||
            HashContract(written.Plan.Schema, written.Plan) != identity.PlanSha256 ||
            written.Certificate is not { } certificate || written.CertificateSha256 != identity.CertificateSha256 ||
            HashContract(identity.Selection == "dedicated" ? "circuitweave.ram-writeback-certificate/v6" :
                "circuitweave.ram-writeback-certificate/v8",
                new { identity.RequestSha256, identity.SnapshotSha256, identity.Selection, Certificate = certificate }) != identity.CertificateSha256 ||
            written.MemoryMapping is not { } mapping || written.MemoryMappingSha256 != identity.MappingSha256 ||
            Sha(mapping) != identity.MappingSha256)
            throw new InvalidDataException("Folded publication differs from the verified RTL replay or its CAS precondition.");

        (ClockedCandidate? candidate, HwValidatedDesign? design) = compilation.OpenClockedPublication(requestSha256, parsed.SnapshotDigest!);
        if (candidate.HwirSha256 != identity.LoweredHwirSha256 || candidate.RtlSha256 != identity.RtlSha256 ||
            compilation.HwirSha256 != identity.LoweredHwirSha256 ||
            !Pin(identity.RtlSha256) || !Pin(identity.MappingSha256) ||
            !Pin(identity.CertificateSha256) || !Pin(identity.PlanSha256))
            throw new InvalidDataException("Folded publication candidate differs from the issued replay.");
        if (compilation.Artifacts.Sum(artifact => artifact.ByteLength) > 5 * 1024 * 1024)
            throw new InvalidDataException("Folded candidate exceeds the RTL and HWIR byte budget.");
        byte[] hwir = candidate.CopyHwir();
        byte[] rtl = candidate.CopyRtl() ?? throw new InvalidDataException("Folded publication requires emitted RTL.");

        byte[] ownedMapping = (byte[])mapping.Clone();
        if (Sha(ownedMapping) != identity.MappingSha256)
            throw new InvalidDataException("Folded mapping changed before publication.");
        string candidateSha256 = RamEvidenceImport.FoldedCandidateDigest(identity);
        byte[] lineage = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-folded-lineage/v1",
            compilerInvocation = identity.Invocation, candidateSha256, requestSha256, snapshotSha256 = parsed.SnapshotDigest,
            producerImageSha256 = image, producerSourceSnapshotSha256 = source,
            identity.Selection, identity.BirSha256, identity.ParentArchitectureSha256,
            identity.ParentCheckpointSha256, identity.ParentHwirSha256, identity.PlanSha256,
            identity.CertificateSha256, identity.MappingSha256, identity.LoweredHwirSha256, identity.RtlSha256,
            plan = JsonSerializer.SerializeToElement(written.Plan), certificate = JsonSerializer.SerializeToElement(certificate),
            publication = "CandidateOnly", verification = "NotRun"
        }, JsonSerializerOptions.Web);
        string lineageSha = Sha(lineage);
        HwSourceOrigin[] origins = design.Design.Modules.SelectMany(module => module.Nodes)
            .Select(node => node.Origin).OfType<HwSourceOrigin>().Distinct().ToArray();
        StudioSupplementArtifact[] supplements = CreateSourceSupplements(request, parsed, origins).Concat(captureSupplements)
            .Concat(new StudioSupplementArtifact[]
            {
                new("transition-design", StudioArtifactKind.HardwareIr, "transition.hwir.json", hwir, identity.LoweredHwirSha256),
                new("transition-rtl", StudioArtifactKind.SystemVerilog, "transition.sv", rtl, identity.RtlSha256),
                new("ram-folded-lineage", StudioArtifactKind.CandidateRunProvenance, "ram-folded-lineage.json", lineage, lineageSha),
                new("ram-folded-memory-mapping", StudioArtifactKind.CandidateRunProvenance, "ram-folded-memory-mapping.json", ownedMapping, identity.MappingSha256)
            }).ToArray();
        if (supplements.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != supplements.Length)
            throw new InvalidDataException("Duplicate folded publication artifact.");
        // CAS is scoped to the folded project for this request. The Studio publisher
        // refuses to replace a manifest belonging to an ordinary transition project.
        string projectId = "ram-folded-" + requestSha256[..24];
        CompilationStageRecord[] stages = compilation.Stages.Select(stage => stage.Stage == CompilationStage.SymbolResolution
            ? stage with { Status = CompilationStageStatus.Completed, Message = "Exact pinned RAM source symbols were resolved during request admission." }
            : stage).ToArray();
        StudioCompilerPublicationRequest publication = new StudioCompilerPublicationRequest(projectId,
            "C# HLS folded RAM candidate", "folded-" + identity.LoweredHwirSha256[..24], design,
            new HwTargetDescription(request.Target.Name, request.Target.Family, request.Target.Backend),
            stages, Supplements: supplements, SourceDigest: parsed.SnapshotDigest,
            ExpectedManifestSha256: expectedManifestSha256, RequireMissingManifest: requireMissingManifest);

        string Prepare(CSharpHlsCompilationResult published)
        {
            if (published.Publication.Status != StudioPublicationStatus.CandidateOnly ||
                published.Publication.StableManifestPath != Path.Combine(Path.GetFullPath(workspace), "studio.project.json") ||
                published.Domain.Invocation != identity.Invocation ||
                published.RequestSha256 != requestSha256 || published.SnapshotSha256 != parsed.SnapshotDigest ||
                published.HwirSha256 != identity.LoweredHwirSha256 ||
                published.ArtifactSha("transition-design") != identity.LoweredHwirSha256 ||
                published.ArtifactSha("transition-rtl") != identity.RtlSha256 ||
                published.ArtifactSha("ram-folded-lineage") != lineageSha ||
                published.ArtifactSha("ram-folded-memory-mapping") != identity.MappingSha256)
                throw new InvalidDataException("Published folded inventory differs from the verified replay.");
            foreach (StudioSupplementArtifact? supplement in supplements.Where(artifact => !artifact.Unindexed))
                if (published.ArtifactSha(supplement.Id) != supplement.Sha256 || Sha(supplement.Bytes) != supplement.Sha256)
                    throw new InvalidDataException("Published folded supplement differs from its pin.");
            byte[] response = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.ram-folded-publication/v1", status = "CandidateOnly",
                compilerInvocation = identity.Invocation.ToString("D"), candidateSha256, requestSha256,
                snapshotSha256 = parsed.SnapshotDigest, projectId, producerImageSha256 = image,
                captureSha256 = request.CaptureSha256, companionSha256 = request.Companion.Sha256,
                producerSourceSnapshotSha256 = source, identity.Selection, identity.BirSha256,
                identity.ParentArchitectureSha256, identity.ParentCheckpointSha256, identity.ParentHwirSha256,
                identity.PlanSha256, identity.CertificateSha256, identity.MappingSha256,
                hwirSha256 = identity.LoweredHwirSha256, identity.RtlSha256, lineageSha256 = lineageSha,
                publication = published.Publication.StableManifestPath, published.Publication.ManifestSha256,
                published.Publication.SnapshotDigest, policy = "NotEstablished", verification = "NotRun", independentlyVerified = false,
                artifacts = published.Domain.Artifacts.OrderBy(a => a.Id, StringComparer.Ordinal)
            }, JsonSerializerOptions.Web);
            if (response.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - Encoding.UTF8.GetByteCount(Environment.NewLine))
                throw new InvalidDataException("Folded publication result exceeds its output budget.");
            return Encoding.UTF8.GetString(response);
        }
        return CSharpHlsPublicationService.PublishAsync(publication, workspace, requestSha256, request.Companion.Sha256,
            "transition-design", identity.LoweredHwirSha256, new FoldedRtlProfileResult(), identity.Invocation, Prepare, _token);
    }
}
