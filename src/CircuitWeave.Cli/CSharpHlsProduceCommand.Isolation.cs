using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsProduceCommand
{
    // Preserve the isolation receipt alongside the frozen candidate. No production backend acceptance.
    private static int DispatchPrototypeRtl(HwValidatedDesign design, Dictionary<string, string> options,
        CSharpHlsToolchainV1 toolchain, string requestPin, string sourcePin, string symbolPin,
        CSharpHlsRequestResultV2 parsed, IReadOnlyList<HwSourceOrigin> origins, string workspace,
        string producerImageSha256, string producerSourceSnapshotSha256)
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                throw new InvalidOperationException("Prototype RTL dispatch requires Linux isolation.");
            string runId = options["--prototype-rtl-run-id"];
            string profilePin = options["--prototype-rtl-profile-sha256"].ToLowerInvariant();
            using var stream = File.OpenRead(options["--prototype-rtl-profile"]);
            if (stream.Length is < 1 or > PrototypeLinuxRtlCandidateProfileV2.MaximumProfileBytes)
                throw new InvalidDataException("Invalid isolation profile length.");
            byte[] bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Isolation profile changed.");
            var profile = PrototypeLinuxRtlCandidateProfileV2.Read(bytes, profilePin);
            if (toolchain.CirctExecutableSha256 != profile.EmitterSha256 ||
                toolchain.CirctExecutablePath != Path.Combine(profile.ToolchainDirectory, "bin", "firtool"))
                throw new InvalidDataException("Request and isolation profile must pin the same firtool.");
            string directory = Path.Combine(profile.CandidateOutputRoot, "candidate-" +
                Sha(System.Text.Encoding.UTF8.GetBytes(runId + "\n" + requestPin)));
            var emission = new CirctCliBackend().EmitIsolatedPrototypeCandidateAsync(design, bytes,
                profilePin, runId, requestPin, sourcePin, symbolPin, directory).GetAwaiter().GetResult();
            var request = parsed.Request!;
            string snapshotPin = parsed.SnapshotDigest!;
            byte[] rtl = System.Text.Encoding.UTF8.GetBytes(emission.Rtl.Content);
            if (Sha(rtl) != emission.Receipt.OutputSha256 || emission.Qualification != "CandidateOnly")
                throw new InvalidDataException("Candidate bytes changed before publication.");
            byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
            byte[] evidence = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.isolated-scalar-publication/v1", status = emission.Qualification,
                requestSha256 = requestPin, snapshotSha256 = snapshotPin, captureSha256 = request.CaptureSha256,
                companionSha256 = request.Companion.Sha256, producerImageSha256, producerSourceSnapshotSha256,
                validatorDigest = design.CanonicalDigest, hwirSha256 = Sha(hwir), verification = "NotRun",
                trust = emission.TrustState, receipt = emission.Receipt
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            StudioSupplementArtifact[] supplements = [
                .. CreateSourceSupplements(request, parsed, origins),
                new("isolated-design", StudioArtifactKind.HardwareIr, "isolated.hwir.json", hwir, Sha(hwir)),
                new("isolated-rtl", StudioArtifactKind.SystemVerilog, "isolated.sv", rtl, Sha(rtl)),
                new("isolated-provenance", StudioArtifactKind.CandidateRunProvenance,
                    "isolated-provenance.json", evidence, Sha(evidence))];
            var stages = Enum.GetValues<CompilationStage>().Select(stage => stage switch
            {
                CompilationStage.SymbolResolution or CompilationStage.SourceAdmission or
                CompilationStage.HardwareIrValidation or CompilationStage.RtlEmission =>
                    new CompilationStageRecord(stage, CompilationStageStatus.Completed, "Isolated scalar candidate."),
                _ => new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                    "Prototype does not authorize bindings, verify RTL or promote evidence.")
            }).ToArray();
            var publication = new StudioCompilerPublicationRequest("isolated-" + requestPin[..24],
                "Isolated C# candidate " + request.Intent.ModuleName, "isolated-" + emission.Receipt.InvocationSha256[..24],
                design, new HwTargetDescription(request.Target.Name, request.Target.Family, request.Target.Backend,
                    ToolchainDigest: profile.EmitterSha256), stages, Supplements: supplements, SourceDigest: snapshotPin);
            var published = new StudioSnapshotPublisher().PublishAsync(publication, Path.GetFullPath(workspace))
                .GetAwaiter().GetResult();
            Console.WriteLine(JsonSerializer.Serialize(new { status = emission.Qualification,
                publication = published.StableManifestPath, publicationStatus = published.Status.ToString(),
                studioSnapshot = published.SnapshotDigest, provenanceSha256 = Sha(evidence),
                code = "CWHLS0000", snapshotDigest = snapshotPin, validatorDigest = design.CanonicalDigest,
                candidateOutputDirectory = directory, rtlEmitted = true, independentlyVerified = false,
                trust = emission.TrustState, receipt = emission.Receipt },
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or JsonException or OverflowException or
            System.ComponentModel.Win32Exception or TimeoutException or OperationCanceledException or NotSupportedException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2105",
                message = BoundMessage(ex.Message) }));
            return 2;
        }
    }
}
