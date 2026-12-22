using CircuitWeave.Orchestration;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsScheduledArchitecture(string ProblemDigest, long PeriodPicoseconds, HwTimingContract Timing,
    IReadOnlyList<ScheduleResourceCapacity> Resources,
    IReadOnlyList<ScheduledRootBinding> Roots, IReadOnlyList<ScheduleAssignment> Assignments);

internal sealed record RamPhysicalPublication(string Selection, string BirSha256, string BirCheckpointSha256,
    string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256, string RtlSha256,
    string AllocationSha256, string LineageSha256);

internal abstract record HlsProfileResult(string ProfileId);
internal sealed record ScalarProfileResult(string Id) : HlsProfileResult(Id);
internal sealed record ClockedProfileResult(string Id, CSharpHlsScheduledArchitecture? Architecture,
    HardwareVariantResult? Variant, BoundedTransactionCompletion? TransactionCompletion = null,
    TransactionFsmTiming? TransactionTiming = null) : HlsProfileResult(Id);

// Only the transport adapter knows the Studio receipt and design-index wire format.
internal sealed record CSharpHlsCompilationResult(CompilationResult<HlsProfileResult> Domain,
    StudioPublicationReceipt Publication, CSharpHlsDesignIndexV1? Index)
{
    internal const string RamSchemaV2 = "circuitweave.ram-compilation-result/v2";
    internal const string SchemaV1 = "circuitweave.csharp-hls-compilation-result/v1";
    internal string SnapshotSha256 => Domain.SnapshotSha256;
    internal string RequestSha256 => Domain.RequestSha256;
    internal string HwirSha256 => Domain.HwirSha256 ?? throw new InvalidDataException("Missing HWIR.");
    internal string ArtifactSha(string id) => Domain.ArtifactSha(id);
    internal object ProvenancePointer(string schema, string artifactId)
    {
        CompilerArtifact? artifact = Domain.Artifacts.SingleOrDefault(a => a.Id == artifactId);
        if (artifact?.Kind != nameof(StudioArtifactKind.CandidateRunProvenance))
            throw new InvalidDataException("Missing publication provenance artifact: " + artifactId);
        return new { schema, artifactId, sha256 = artifact.Sha256 };
    }

    internal string SerializeV1(CSharpHlsRequestV2 request,
        string producerImageSha256, string producerSourceSnapshotSha256,
        JsonElement? producerReceipt = null) =>
        Serialize(request, producerImageSha256, producerSourceSnapshotSha256, producerReceipt, null);

    internal string SerializeRamV2(CSharpHlsRequestV2 request, string producerImageSha256,
        string producerSourceSnapshotSha256, RamPhysicalPublication physical)
    {
        if (Domain.Profile.ProfileId != HwClockedProfiles.TransactionFsm ||
            !RamArchitectureIntent.SupportedPolicies.Contains(physical.Selection, StringComparer.Ordinal) ||
            new[] { physical.BirSha256, physical.BirCheckpointSha256, physical.ArchitectureCheckpointSha256,
                physical.HwirCheckpointSha256, physical.HwirSha256, physical.RtlSha256,
                physical.AllocationSha256, physical.LineageSha256 }
                .Any(pin => pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower)) ||
            physical.HwirSha256 != HwirSha256 || physical.RtlSha256 != ArtifactSha("transition-rtl") ||
            physical.AllocationSha256 != ArtifactSha("ram-allocation") ||
            physical.LineageSha256 != ArtifactSha("ram-architecture-lineage"))
            throw new InvalidDataException("RAM publication differs from the selected physical candidate.");
        return Serialize(request, producerImageSha256, producerSourceSnapshotSha256, null, physical);
    }

    private string Serialize(CSharpHlsRequestV2 request, string producerImageSha256,
        string producerSourceSnapshotSha256, JsonElement? producerReceipt, RamPhysicalPublication? physical)
    {
        CSharpHlsDesignIndexV1 index = Index ?? throw new InvalidDataException("A versioned compilation result requires a design index.");
        if (Domain.Outcome != CompilerOutcome.CandidateOnly || Domain.ManifestSha256 != Publication.ManifestSha256 ||
            (Domain.Profile is ScalarProfileResult) != producerReceipt.HasValue)
            throw new InvalidDataException("Candidate profile, receipt or publication identity mismatch.");
        CSharpHlsScheduledArchitecture? scheduledArchitecture = (Domain.Profile as ClockedProfileResult)?.Architecture;
        ClockedProfileResult? clockedProfile = Domain.Profile as ClockedProfileResult;
        TransactionFsmTiming? transactionTiming = clockedProfile?.TransactionTiming;
        if ((Domain.Profile.ProfileId == HwClockedProfiles.TransactionFsm) != (transactionTiming is not null) ||
            (transactionTiming is null) != (clockedProfile?.TransactionCompletion is null))
            throw new InvalidDataException("A finalized transaction FSM profile requires typed transaction timing.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = physical is null ? SchemaV1 : RamSchemaV2,
            status = Domain.Outcome.ToString(), code = "CWHLS0000", profileId = Domain.Profile.ProfileId,
            requestSha256 = RequestSha256, snapshotSha256 = SnapshotSha256,
            captureSha256 = request.CaptureSha256, companionSha256 = index.CompanionSha256,
            producerImageSha256, producerSourceSnapshotSha256,
            toolchain = request.Toolchain, policy = "NotEstablished", verification = "NotRun",
            independentlyVerified = false, publication = Publication.StableManifestPath,
            manifestSha256 = Publication.ManifestSha256, studioSnapshot = Publication.SnapshotDigest,
            publicationStatus = Publication.Status.ToString(), defaultRootId = index.DefaultRootId,
            hwirSha256 = HwirSha256, scheduleSha256 = Domain.Artifacts.SingleOrDefault(a => a.Id == "retained-schedule")?.Sha256,
            constraintsSha256 = Domain.Artifacts.SingleOrDefault(a => a.Id == "schedule-constraints")?.Sha256,
            scheduledArchitecture, transactionCompletion = clockedProfile?.TransactionCompletion, producerReceipt,
            publicationEvidence = producerReceipt is null ? null : ProvenancePointer(
                CSharpHlsPublicationEvidenceCodecV3.Schema, CSharpHlsPublicationEvidenceCodecV3.ArtifactId),
            atomicReceipt = producerReceipt is null ? null : ProvenancePointer(
                CSharpHlsAtomicProducerReceiptCodecV5.Schema, CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId),
            roots = index.Roots.Select(r => new { r.RootId, r.Status, r.Code, r.SymbolIdentitySha256,
                r.DesignArtifactId, r.DesignArtifactSha256, r.RtlStatus, r.RtlArtifactId, r.RtlArtifactSha256 }),
            stages = Domain.Stages.Select(s => new { stage = s.Stage.ToString(), status = s.Status.ToString(), s.Message }),
            artifacts = Domain.Artifacts.OrderBy(a => a.Id, StringComparer.Ordinal).Select(a =>
                new { a.Id, kind = a.Kind, a.RelativePath, a.ByteLength, a.Sha256 })
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        if (transactionTiming is not null)
        {
            JsonObject root = JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException("Compilation result is not a JSON object.");
            if (physical is not null)
                root["physical"] = JsonSerializer.SerializeToNode(physical, JsonSerializerOptions.Web);
            root["transactionTiming"] = JsonSerializer.SerializeToNode(TransactionTimingWire(transactionTiming));
            bytes = JsonSerializer.SerializeToUtf8Bytes(root);
        }
        // The CLI terminates the JSON record with a newline inside the stdout budget.
        if (bytes.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - Encoding.UTF8.GetByteCount(Environment.NewLine))
            throw new InvalidDataException("Compilation result exceeds 512 KiB.");
        return Encoding.UTF8.GetString(bytes);
    }

    internal static object TransactionTimingWire(TransactionFsmTiming timing) => new
    {
        minimumEnabledEdges = timing.MinimumEnabledEdges,
        maximumEnabledEdges = timing.MaximumEnabledEdges,
        clockPort = timing.ClockPort,
        enablePort = timing.EnablePort,
        completionPort = timing.CompletionPort,
        timingKind = timing.TimingKind.ToString(),
        launchPolicy = timing.LaunchPolicy.ToString(),
        completionProtocol = timing.CompletionProtocol.ToString(),
        stallPolicy = timing.StallPolicy.ToString()
    };
}

internal static class CSharpHlsPublicationService
{
    internal static async Task<CSharpHlsCompileResponse> PublishAsync(StudioCompilerPublicationRequest publication,
        string workspace, string requestSha256, string companionSha256, string hwirArtifactId, string hwirSha256,
        HlsProfileResult profile, Guid invocation, Func<CSharpHlsCompilationResult, string> prepare, CancellationToken token,
        Func<Guid, CancellationToken, Task<bool>>? authorizeClaim = null, bool streamReceipt = false,
        CSharpHlsAppliedRunV1.PreparedEvidence? appliedRun = null)
    {
        Func<Guid, string, CancellationToken, bool>? authorizeMove = null;
        CSharpHlsAppliedRunV1.CommittedPins? authorizedPins = null;
        if (appliedRun is not null)
        {
            if (authorizeClaim is null || invocation == Guid.Empty || invocation != appliedRun.Invocation ||
                requestSha256 != appliedRun.Pins.RequestSha256 || publication.SourceDigest != appliedRun.Pins.SnapshotSha256 ||
                appliedRun.Decision.EffectiveMode is not { } mode)
                throw new InvalidDataException("Applied run does not match the authorized publication.");
            publication = CSharpHlsAppliedRunV1.PreparePublication(publication, appliedRun.Decision,
                appliedRun.Session, appliedRun.SessionBytes.Span, appliedRun.ResultBytes.Span, appliedRun.Pins, token);
            var expected = new CSharpHlsAppliedRunV1.ClaimPins(appliedRun.Pins,
                publication.Supplements!.Single(item => item.Id == "csharp-hls-applied-run").Sha256,
                appliedRun.Session.RunId, appliedRun.Session.ProducerId, appliedRun.Session.SemanticProfile,
                mode, appliedRun.Decision.PolicySha256,
                publication.Supplements!.Single(item => item.Id == "csharp-hls-run-policy-result").Sha256);
            var recover = authorizeClaim;
            authorizeMove = (attempt, manifest, ct) =>
            {
                var proposal = new CSharpHlsAppliedRunV1.Proposal(invocation, attempt, manifest);
                if (appliedRun.Lease.ReadLivePins(proposal, ct) is not { } actual || actual != expected)
                    return false;
                authorizedPins = new(proposal, actual);
                return true;
            };
            authorizeClaim = async (attempt, ct) =>
            {
                if (authorizedPins is not { } original || original.Publication.Attempt != attempt ||
                    appliedRun.Lease.ReadLivePins(original.Publication, ct) != original.Pins ||
                    !await recover(attempt, ct).ConfigureAwait(false))
                    return false;
                ct.ThrowIfCancellationRequested();
                return appliedRun.Lease.ReadLivePins(original.Publication, ct) == original.Pins;
            };
        }
        CompilerPublication<(string Payload, string Manifest)> publicationResult = await CompilerPublication<(string Payload, string Manifest)>.CommitAsync(ct =>
            PrepareAndCommitAsync(publication, workspace, requestSha256, companionSha256, hwirArtifactId,
                hwirSha256, profile, invocation, result =>
                {
                    string payload = prepare(result);
                    if (authorizeClaim is not null && !CSharpHlsProduceCommand.FitsCommittedFrame(payload, streamReceipt))
                        throw new InvalidDataException("Core publication response exceeds the live receipt capacity.");
                    return (payload, result.Publication.ManifestSha256);
                }, ct, authorizeClaim, authorizeMove),
            token).ConfigureAwait(false);
        CSharpHlsAppliedRunV1.CommittedPins? handoffPins = null;
        if (publicationResult.Outcome == PublicationOutcome.Committed && appliedRun is not null &&
            authorizedPins is { } original && original.Publication.ManifestSha256 == publicationResult.Result.Manifest)
        {
            try
            {
                if (appliedRun.Lease.ReadLivePins(original.Publication, token) == original.Pins)
                    handoffPins = original;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                InvalidOperationException or OperationCanceledException)
            {
                // Publication is already committed. Loss of lease prevents policy
                // disclosure, but cannot undo or reclassify the committed manifest.
            }
        }
        return publicationResult.Outcome switch
        {
            PublicationOutcome.Committed => new(CompilerOutcome.CandidateOnly, publicationResult.Result.Payload,
                Publication: PublicationOutcome.Committed)
                {
                    CommittedManifestSha256 = publicationResult.Result.Manifest,
                    AppliedRunPins = handoffPins
                },
            PublicationOutcome.Cancelled => new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                { status = "Cancelled", publication = "Cancelled" }), true, PublicationOutcome.Cancelled),
            PublicationOutcome.CommitUnknown => UnconfirmedResponse(publicationResult.Unconfirmed!),
            _ => new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                { status = "Refused", code = "CWHLS2003", publication = "Failed", message = publicationResult.Failure }),
                true, PublicationOutcome.Failed)
        };
    }

    internal static CSharpHlsCompileResponse UnconfirmedResponse(CompilerPublicationUnconfirmedException error) =>
        new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
        {
            status = "Refused", code = "CWHLS2003", publication = "CommitUnknown",
            message = error.Message,
            proposedManifestSha256 = error.ProposedManifestSha256,
            observedManifestSha256 = error.ObservedManifestSha256
        }), true, PublicationOutcome.CommitUnknown)
        {
            UnconfirmedAttempt = error.PublicationAttemptId is { } id && id != Guid.Empty
                ? (id, error.PredecessorManifestSha256) : null
        };

    private static Task<TResult> PrepareAndCommitAsync<TResult>(StudioCompilerPublicationRequest publication,
        string workspace, string requestSha256, string companionSha256, string hwirArtifactId, string hwirSha256,
        HlsProfileResult profile, Guid invocation, Func<CSharpHlsCompilationResult, TResult> prepare, CancellationToken token,
        Func<Guid, CancellationToken, Task<bool>>? authorizeClaim, Func<Guid, string, CancellationToken, bool>? authorizeMove)
    {
        if (publication.SourceDigest is not { } snapshot || !CSharpHlsCompileService.Digest(snapshot) ||
            !CSharpHlsCompileService.Digest(requestSha256) || !CSharpHlsCompileService.Digest(hwirSha256) ||
            !CSharpHlsCompileService.Digest(companionSha256) || invocation == Guid.Empty)
            throw new InvalidDataException("Missing compilation identity.");
        StudioSupplementArtifact? indexArtifact = publication.Supplements?.SingleOrDefault(a => a.Id == "csharp-hls-design-index");
        byte[]? indexBytes = indexArtifact?.Bytes.ToArray();
        CSharpHlsDesignIndexV1? index = indexBytes is null ? null : CSharpHlsDesignIndexCodecV1.Parse(indexBytes);
        string? indexSha256 = indexBytes is null ? null : CSharpHlsDesignIndexCodecV1.Sha256(indexBytes);
        var publisher = new StudioSnapshotPublisher();
        string root = Path.GetFullPath(workspace);
        if (authorizeMove is not null)
            return publisher.PublishWithResultAsync(publication, root, PrepareResult, token, authorizeClaim!, authorizeMove);
        return authorizeClaim is null
            ? publisher.PublishWithResultAsync(publication, root, PrepareResult, token)
            : publisher.PublishWithResultAsync(publication, root, PrepareResult, token, authorizeClaim);

        TResult PrepareResult(StudioPublicationReceipt receipt, IReadOnlyList<StudioArtifactReference> artifacts)
        {
            CompilationResult<HlsProfileResult> domain = new CompilationResult<HlsProfileResult>(
                invocation, requestSha256, snapshot, hwirSha256,
                CompilerOutcome.CandidateOnly, [.. publication.ValidatedDesign.Diagnostics],
                [.. publication.Stages], [.. artifacts.Select(a => new CompilerArtifact(a.Id, a.Kind.ToString(),
                    a.RelativePath, a.ByteLength ?? throw new InvalidDataException("Missing artifact length."),
                    a.Sha256 ?? throw new InvalidDataException("Missing artifact digest.")))],
                receipt.ManifestSha256, profile);
            CSharpHlsCompilationResult result = new CSharpHlsCompilationResult(domain, receipt, index);
            if (!string.Equals(result.ArtifactSha(hwirArtifactId), hwirSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Selected HWIR differs from the publication artifact.");
            if (index is not null && indexSha256 is not null)
                VerifyIndex(result, index, indexSha256,
                    companionSha256, hwirArtifactId, publication.ValidatedDesign.CanonicalDigest);
            return prepare(result);
        }
    }

    private static void VerifyIndex(CSharpHlsCompilationResult result, CSharpHlsDesignIndexV1 index,
        string indexSha256, string companionSha256, string hwirArtifactId, string validatorDigest)
    {
        CSharpHlsDesignIndexEntryV1 selected = index.Roots.Single(r => r.RootId == index.DefaultRootId);
        if (index.SnapshotSha256 != result.SnapshotSha256 || index.CompanionSha256 != companionSha256 ||
            selected.DesignArtifactId != hwirArtifactId || selected.CanonicalHwirSha256 != result.HwirSha256 ||
            selected.ValidatorDigest != validatorDigest || selected.DesignArtifactSha256 != result.HwirSha256)
            throw new InvalidDataException("Compilation result and published design index disagree.");
        Dictionary<string, CompilerArtifact> artifacts = result.Domain.Artifacts.ToDictionary(a => a.Id, StringComparer.Ordinal);
        bool Matches(string id, StudioArtifactKind kind, string? sha) =>
            artifacts.TryGetValue(id, out CompilerArtifact? artifact) && artifact.Kind == kind.ToString() && artifact.Sha256 == sha;
        if (!Matches("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance, indexSha256))
            throw new InvalidDataException("Compilation result and published design index disagree.");
        foreach (CSharpHlsDesignIndexEntryV1 root in index.Roots)
        {
            if (root.DesignArtifactId is { } design && !Matches(design, StudioArtifactKind.HardwareIr, root.DesignArtifactSha256) ||
                root.RtlArtifactId is { } rtl && !Matches(rtl, StudioArtifactKind.SystemVerilog, root.RtlArtifactSha256))
                throw new InvalidDataException("Compilation result contains an unbound design or RTL artifact.");
        }
    }
}
