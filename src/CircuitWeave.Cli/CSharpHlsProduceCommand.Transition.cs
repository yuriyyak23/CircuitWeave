using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsProduceCommand
{
    private static int PublishTransition(HwValidationResult validation, CSharpHlsTransitionV1 transition,
        IReadOnlyList<ClockedStateWriteV1> writes, CSharpHlsRequestV2 request,
        CSharpHlsRequestResultV2 parsed, string requestSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string workspace)
    {
        if (!validation.Accepted || validation.Validated is not { } design)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2018",
                diagnostics = validation.Diagnostics, snapshotDigest = parsed.SnapshotDigest }));
            return 2;
        }
        var module = design.Design.Modules.Single();
        var origins = module.Nodes.Select(n => n.Origin).OfType<HwSourceOrigin>().Distinct().ToArray();
        byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
        string digest = Sha(hwir);
        var evidence = new
        {
            schema = "circuitweave.csharp-hls-transition-candidate/v1", status = "CandidateOnly",
            requestSha256, snapshotSha256 = parsed.SnapshotDigest, captureSha256 = request.CaptureSha256,
            companionSha256 = request.Companion.Sha256, producerImageSha256, producerSourceSnapshotSha256,
            profileId = CSharpHlsTransitionV1.Profile, transition, writes, latencyCycles = 1, initiationInterval = 1,
            hwirSha256 = digest, validatorDigest = design.CanonicalDigest, rtl = "NotRun",
            verification = "NotRun", independentlyVerified = false
        };
        byte[] record = JsonSerializer.SerializeToUtf8Bytes(evidence,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        StudioSupplementArtifact[] supplements = [
            .. CreateSourceSupplements(request, parsed, origins),
            new("transition-design", StudioArtifactKind.HardwareIr, "transition.hwir.json", hwir, digest),
            new("transition-provenance", StudioArtifactKind.CandidateRunProvenance,
                "transition-provenance.json", record, Sha(record))];
        var stages = Enum.GetValues<CompilationStage>().Select(stage => stage switch
        {
            CompilationStage.BindingAuthorization or CompilationStage.SymbolResolution or
            CompilationStage.SourceAdmission or CompilationStage.HardwareIrValidation =>
                new CompilationStageRecord(stage, CompilationStageStatus.Completed,
                    "Explicit next-state equations resolved from pinned scalar companions."),
            _ => new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                "Outside the synchronous candidate publication.")
        }).ToArray();
        var publication = new StudioCompilerPublicationRequest("transition-" + requestSha256[..24],
            "C# transition " + transition.ModuleName, "transition-" + digest[..24], design,
            new HwTargetDescription(request.Target.Name, request.Target.Family, request.Target.Backend),
            stages, Supplements: supplements, SourceDigest: parsed.SnapshotDigest);
        var receipt = new StudioSnapshotPublisher().PublishAsync(publication, Path.GetFullPath(workspace))
            .GetAwaiter().GetResult();
        Console.WriteLine(JsonSerializer.Serialize(new { status = "CandidateOnly", code = "CWHLS0000",
            publication = receipt.StableManifestPath, studioSnapshot = receipt.SnapshotDigest,
            snapshotDigest = parsed.SnapshotDigest, hwirSha256 = digest, requestSha256,
            provenanceSha256 = Sha(record), rtlEmitted = false, independentlyVerified = false }));
        return 0;
    }
}
