using CircuitWeave.ToolBridge;
using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Frontend;
using System.Text.Json.Nodes;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private async Task<CSharpHlsCompileResponse> CompleteTransitionAsync(HardwareCompiler compiler, HwValidationResult validation, CSharpHlsTransitionV1? transition,
        IReadOnlyList<ClockedStateWriteV1> writes, CSharpHlsRequestV2 request,
        CSharpHlsRequestResultV2 parsed, string requestSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string workspace, bool emitClocked,
        IReadOnlyList<StudioSupplementArtifact> captureSupplements, bool unifiedResult, RetainedSchedule? schedule = null,
        IReadOnlyList<ScheduledRootBinding>? scheduledRoots = null)
    {
        CompilationResult<ClockedCompilationOutcome> outcome = await compiler.CompileAsync(new ClockedCompilationRequest(validation, emitClocked)
            { TemporalUnit = _temporalUnit }, _token).ConfigureAwait(false);
        return await PublishTransitionAsync(outcome, transition, writes, request, parsed, requestSha256,
            producerImageSha256, producerSourceSnapshotSha256, workspace, captureSupplements,
            unifiedResult, schedule, scheduledRoots).ConfigureAwait(false);
    }

    private async Task<CSharpHlsCompileResponse> PublishScalarClockedVariantAsync(
        CompilationResult<ClockedCompilationOutcome> outcome, HardwareSemanticGraph graph,
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed, string requestSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string workspace,
        IReadOnlyList<StudioSupplementArtifact> captureSupplements)
    {
        if (graph.InputsId != parsed.SnapshotDigest || graph.Roots.Length != 1 || parsed.SelectedRoot is null)
            throw new InvalidDataException("Clocked architecture variant differs from its admitted scalar root.");
        return await PublishTransitionAsync(outcome, null, [], request, parsed, requestSha256,
            producerImageSha256, producerSourceSnapshotSha256, workspace, captureSupplements, true,
            null, null, graph: graph, scalarClockedVariant: true).ConfigureAwait(false);
    }

    private sealed record PartialStageReference(string stage, string checkpointSha256);
    private sealed record PartialRamArtifacts(string schema, PartialStageReference bir,
        PartialStageReference architecture, PartialStageReference hwir, string artifactId, string artifactSha256);

    // Studio's closed CWHLS2018 envelope allows 128 KiB including WriteLine,
    // 256 diagnostics and 512 UTF-16 code units per message. Reserve space for
    // pins, stage lineage and an explicit omission marker. Keep full SDK data.
    private static CSharpHlsCompileResponse BackendFailure(Guid invocation, string requestSha256,
        string snapshotDigest, string? hwirSha256, string? checkpointSha256, PartialRamArtifacts? partialStages,
        string? failedSelection, IReadOnlyList<HwDiagnostic> source)
    {
        List<HwDiagnostic> diagnostics = [];
        int remaining = 124 * 1024;
        foreach (HwDiagnostic item in source)
        {
            if (diagnostics.Count == 255 && source.Count > 256) break;
            HwDiagnostic bounded = item with
            {
                Message = item.Message.Length <= 512 ? item.Message : item.Message[..511] + "…",
                SourcePath = item.SourcePath is { Length: > 4096 } ? null : item.SourcePath
            };
            int bytes = JsonSerializer.SerializeToUtf8Bytes(bounded).Length + 1;
            if (bytes > remaining) break;
            remaining -= bytes;
            diagnostics.Add(bounded);
        }
        if (diagnostics.Count < source.Count)
            diagnostics.Add(new("CWHLS2018", HwDiagnosticSeverity.Warning,
                $"{source.Count - diagnostics.Count} additional backend diagnostics omitted by the report limit."));
        return new(CompilerOutcome.BackendFailed, JsonSerializer.Serialize(new
        {
            status = "BackendFailed", code = "CWHLS2018", diagnostics, snapshotDigest, requestSha256,
            invocation, hwirSha256, checkpointSha256, partialStages, failedSelection,
            publication = "NotRun", verification = "NotRun"
        }));
    }

    private static CSharpHlsCompileResponse ClockedFailure<TProfile>(CompilationResult<TProfile> compilation,
        string requestSha256, string snapshotDigest, string? bir = null, string? architecture = null, string? hwir = null, string? failedSelection = null)
    {
        PartialRamArtifacts? partial = null;
        if (compilation.Outcome == CompilerOutcome.BackendFailed)
        {
            _ = compilation.OpenPartialHwir(requestSha256, snapshotDigest);
            if (bir is not null || architecture is not null || hwir is not null)
            {
                if (bir is null || architecture is null || hwir is null ||
                    !Digest(bir) || !Digest(architecture) || !Digest(hwir))
                    throw new InvalidDataException("Incomplete RAM partial stage lineage.");
                partial = new("circuitweave.partial-ram-stages/v1", new("Bir", bir),
                    new("Architecture", architecture), new("Hwir", hwir), "transition-design",
                    compilation.ArtifactSha("transition-design"));
            }
            return BackendFailure(compilation.Invocation, requestSha256, snapshotDigest, compilation.HwirSha256,
                (compilation.Profile as HardwareVariantResult)?.CheckpointSha256 ?? partial?.hwir.checkpointSha256,
                partial, failedSelection, compilation.Diagnostics);
        }
        if (compilation.Outcome == CompilerOutcome.CandidateOnly)
            throw new InvalidDataException("A partial stage cannot be reported as a completed clocked failure.");
        return new(compilation.Outcome, JsonSerializer.Serialize(new
        {
            status = compilation.Outcome.ToString(), code = "CWHLS2018",
            diagnostics = compilation.Diagnostics, snapshotDigest, requestSha256,
            invocation = compilation.Invocation, hwirSha256 = compilation.HwirSha256,
            checkpointSha256 = (compilation.Profile as HardwareVariantResult)?.CheckpointSha256 ?? partial?.hwir.checkpointSha256,
            partialStages = partial, failedSelection,
            publication = "NotRun", verification = "NotRun"
        }));
    }

    private static JsonElement ReadVariantPublication(CSharpHlsCompileResponse response, RamVariantCheckpoint variant,
        string request, string snapshot, string workspace, CancellationToken token)
    {
        if (response.Outcome != CompilerOutcome.CandidateOnly || response.Publication != PublicationOutcome.Committed || response.Payload is null)
            throw new InvalidDataException("RAM variant publication did not commit.");
        using JsonDocument document = JsonDocument.Parse(response.Payload, new JsonDocumentOptions { AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        string expected = Path.Combine(workspace, "studio.project.json");
        if (root.GetProperty("publication").GetString() != expected ||
            root.GetProperty("requestSha256").GetString() != request ||
            root.GetProperty("snapshotSha256").GetString() != snapshot ||
            root.GetProperty("hwirSha256").GetString() != variant.HwirSha256 ||
            root.GetProperty("manifestSha256").GetString() is not { } manifestPin || !Digest(manifestPin))
            throw new InvalidDataException("RAM variant manifest pins differ from the committed candidate.");
        _ = CSharpHlsOpenRamVariantsCommand.ReadPinned(expected, manifestPin, 8 * 1024 * 1024, token);
        Dictionary<string, string?> artifacts = root.GetProperty("artifacts").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("sha256").GetString());
        if (variant.RtlSha256 is null || artifacts.GetValueOrDefault("transition-rtl") != variant.RtlSha256 ||
            artifacts.GetValueOrDefault("transition-design") != variant.HwirSha256 ||
            new[] { "ram-allocation", "ram-loop-bound", "ram-architecture-lineage" }
                .Any(id => !Digest(artifacts.GetValueOrDefault(id) ?? "")))
            throw new InvalidDataException("RAM variant artifact pins or lineage are incomplete.");
        JsonElement publication = root.Clone();
        token.ThrowIfCancellationRequested();
        return publication;
    }

    private async Task CommitVariantSetAsync(string path, byte[] manifest, string? previousSet, CancellationToken token)
    {
        using IDisposable commitLock = StudioSnapshotPublisher.AcquireCommitLock(Path.GetDirectoryName(path)!);
        CSharpHlsOpenRamVariantsCommand.ValidatePending(path, manifest, token);
        string proposed = Sha(manifest);
        Guid attemptId = Guid.NewGuid();
        string temporary = path + "." + attemptId.ToString("N") + ".tmp";
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite,
            PublicationFileIdentity.WriterShare);
        FileStream? witness = null;
        bool owned = true;
        try
        {
            stream.Write(manifest);
            stream.Flush(flushToDisk: true);
            witness = PublicationFileIdentity.RetainForMove(stream);
            if (witness is null)
                throw new PlatformNotSupportedException("RAM set publication requires a retained file identity.");
            token.ThrowIfCancellationRequested();
            if (previousSet is not null)
                _ = CSharpHlsOpenRamVariantsCommand.ReadPinned(path, previousSet, 8 * 1024 * 1024, token);
            PublicationFileIdentity.RequireProposal(witness, temporary, manifest, token);
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                File.Move(temporary, path, overwrite: previousSet is not null);
                owned = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Preserve the proposal while installation remains ambiguous.
                owned = false;
                if (!await ConfirmVariantSetInstallationAsync(path, temporary, manifest, proposed, previousSet, attemptId,
                    error, witness, started, token).ConfigureAwait(false))
                {
                    // Reconciliation proved the original proposal is still private.
                    owned = true;
                    throw;
                }
                return;
            }
            if (witness is not null)
                _ = await ConfirmVariantSetInstallationAsync(path, temporary, manifest, proposed, previousSet, attemptId,
                    null, witness, started, token).ConfigureAwait(false);
        }
        finally
        {
            try { if (owned) PublicationFileIdentity.TryRemoveProposal(stream, witness, temporary); }
            finally
            {
                try { witness?.Dispose(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                try { stream.Dispose(); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private async Task<bool> ConfirmVariantSetInstallationAsync(string path, string temporary, byte[] manifest, string proposed,
        string? previous, Guid attemptId, Exception? moveError, FileStream? witness, long started, CancellationToken caller)
    {
        bool moveAcknowledged = moveError is null;
        using var reconciliation = CancellationTokenSource.CreateLinkedTokenSource(
            moveAcknowledged ? caller : CancellationToken.None);
        TimeSpan timeout = TimeSpan.FromSeconds(15);
        TimeSpan remaining = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(started);
        if (remaining <= TimeSpan.Zero)
            reconciliation.Cancel();
        else
            reconciliation.CancelAfter(remaining);
        string? observed = null;
        bool claiming = false;
        try
        {
            for (int delay = 50; ; delay *= 3)
            {
                try { return CheckInstalled(reconciliation.Token); }
                catch (IOException error) when (RetryableVariantSetRead(error))
                {
                    if (delay > 450)
                    {
                        if (witness is null || caller.IsCancellationRequested)
                            throw;
                        // Spend one additional read on the original proposal while the
                        // caller still holds both the commit lock and the move witness.
                        claiming = true;
                        using var claim = CancellationTokenSource.CreateLinkedTokenSource(reconciliation.Token, caller);
                        CheckDeadline(claim.Token);
                        if (_authorizePublicationClaim is null)
                            await Task.Delay(1350, claim.Token).ConfigureAwait(false);
                        else
                        {
                            bool authorized;
                            try
                            {
                                authorized = await _authorizePublicationClaim(attemptId, claim.Token)
                                    .WaitAsync(claim.Token).ConfigureAwait(false);
                            }
                            catch (Exception authorizationError) when (authorizationError is not OutOfMemoryException)
                            {
                                throw new InvalidDataException("The original RAM set claim was not authorized.", authorizationError);
                            }
                            if (!authorized)
                                throw new InvalidDataException("The original RAM set claim was not authorized.");
                        }
                        if (!CheckInstalled(claim.Token))
                            throw new InvalidDataException("The original RAM set proposal is not installed.", error);
                        return true;
                    }
                    await Task.Delay(delay, reconciliation.Token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            JsonException or OperationCanceledException or TimeoutException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new CompilerPublicationUnconfirmedException(proposed, observed,
                moveError is null ? error : new AggregateException(moveError, error))
            {
                PublicationAttemptId = attemptId,
                PredecessorManifestSha256 = previous
            };
        }

        static bool RetryableVariantSetRead(IOException error) =>
            error is not (FileNotFoundException or DirectoryNotFoundException or EndOfStreamException or PathTooLongException);

        void CheckDeadline(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= timeout)
                throw new TimeoutException("RAM set publication reconciliation exceeded its original deadline.");
        }

        bool CheckInstalled(CancellationToken token)
        {
            CheckDeadline(token);
            byte[] current;
            try
            {
                current = CSharpHlsOpenRamVariantsCommand.ReadSetBytes(path, 8 * 1024 * 1024, token);
            }
            catch (FileNotFoundException) when (!moveAcknowledged && !claiming && previous is null && observed is null)
            {
                return RefuseIfProposalStillPrivate(token);
            }
            string? priorObservation = observed;
            observed = Sha(current);
            bool samePredecessor = !moveAcknowledged && !claiming && previous is not null &&
                priorObservation == previous && observed == previous;
            if (priorObservation is not null && !current.AsSpan().SequenceEqual(manifest) && !samePredecessor)
                throw new InvalidDataException("RAM set pointer changed during recovery.");
            if (current.AsSpan().SequenceEqual(manifest))
            {
                using var installed = PublicationFileIdentity.HoldInstalled(witness, path, manifest.Length);
                // The pointer is only authoritative together with its complete pinned generation.
                CSharpHlsOpenRamVariantsCommand.ValidatePending(path, current, token);
                byte[] confirmed = CSharpHlsOpenRamVariantsCommand.ReadSetBytes(path, 8 * 1024 * 1024, token);
                observed = Sha(confirmed);
                token.ThrowIfCancellationRequested();
                if (confirmed.AsSpan().SequenceEqual(manifest))
                {
                    PublicationFileIdentity.RequireProposal(witness, path, manifest, token);
                    CheckDeadline(token);
                    return true;
                }
            }
            else if (!moveAcknowledged && !claiming && previous is not null && observed == previous)
                return RefuseIfProposalStillPrivate(token);
            throw new InvalidDataException("RAM set pointer differs from the original proposal.");
        }

        bool RefuseIfProposalStillPrivate(CancellationToken token)
        {
            if (witness is null)
                throw new InvalidDataException("RAM set recovery requires the original proposal handle.");
            PublicationFileIdentity.RequireProposal(witness, temporary, manifest, token);
            CheckDeadline(token);
            return false;
        }
    }

    internal const string FixedBindingPublicationSchema = "circuitweave.fixed-bindings/v4";

    private async Task<CSharpHlsCompileResponse> PublishTransitionAsync<TProfile>(CompilationResult<TProfile> compilation,
        CSharpHlsTransitionV1? transition, IReadOnlyList<ClockedStateWriteV1> writes,
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed, string requestSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string workspace,
        IReadOnlyList<StudioSupplementArtifact> captureSupplements, bool unifiedResult,
        RetainedSchedule? schedule, IReadOnlyList<ScheduledRootBinding>? scheduledRoots,
        HardwareSemanticGraph? graph = null, bool scalarClockedVariant = false,
        string? memoryBirCheckpointSha256 = null, string? ramBirSha256 = null,
        string? ramSharedOpcode = null, string? architecturePin = null, string? hwirPin = null, string? publicationSuffix = null,
        RankedApproval? approval = null, string? expectedManifestSha256 = null, bool requireMissingManifest = false,
        bool includeFixedBindings = false, bool includeScheduledGraph = false, bool includeRamGraph = false,
        bool isVariantSetChild = false)
    {
        _token.ThrowIfCancellationRequested();
        if (compilation.Outcome != CompilerOutcome.CandidateOnly)
            return ClockedFailure(compilation, requestSha256, parsed.SnapshotDigest!, memoryBirCheckpointSha256, architecturePin, hwirPin);
        CompilationResult<HardwareVariantResult>? variant = compilation as CompilationResult<HardwareVariantResult>;
        (ClockedCandidate? candidate, HwValidatedDesign? design) = compilation.OpenClockedPublication(requestSha256, parsed.SnapshotDigest!);
        CSharpHlsPackedTransitionV1? direct = parsed.PackedTransition;
        CSharpHlsRamTransitionV1? ram = parsed.RamTransition;
        string? scheduleSha256 = captureSupplements.SingleOrDefault(a => a.Id == "retained-schedule")?.Sha256;
        string? constraintsSha256 = captureSupplements.SingleOrDefault(a => a.Id == "schedule-constraints")?.Sha256;
        if (memoryBirCheckpointSha256 is not null && (ram is null || !Digest(memoryBirCheckpointSha256)))
            throw new InvalidDataException("Only a RAM candidate can report a pinned memory BIR checkpoint.");
        if (ramBirSha256 is not null && (ram is null || !Digest(ramBirSha256)) ||
            ramSharedOpcode is not null && (ram is null || ramBirSha256 is null))
            throw new InvalidDataException("RAM architecture lineage requires a pinned RAM BIR candidate.");
        if ((schedule is null) != (scheduleSha256 is null))
            throw new InvalidDataException("A scheduled publication requires its retained schedule artifact.");
        if ((transition is null ? 0 : 1) + (direct is null ? 0 : 1) + (schedule is null ? 0 : 1) +
            (ram is null ? 0 : 1) + (scalarClockedVariant ? 1 : 0) != 1)
            throw new InvalidDataException("Expected one transition source.");
        HwModule module = design.Design.Modules.Single();
        bool transactionFsm = (ram is not null || scalarClockedVariant) &&
            design.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm;
        bool cyclicRamFsm = ram is not null && transactionFsm;
        if (design.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm && !transactionFsm)
            throw new InvalidDataException("Unexpected transaction FSM source.");
        if (transactionFsm && (module.Contract?.Timing is not { } ramTiming ||
            module.Ports.SingleOrDefault(port => port.Name == HwClockedProfiles.ValidOutput) is not
                { Direction: HwPortDirection.Output, Type.Width: 1 }))
            throw new InvalidDataException("A transaction FSM requires bounded timing and an explicit one-bit out_valid completion signal.");
        BoundedTransactionCompletion? transactionCompletion = candidate.TransactionTiming is { } timingContract && transactionFsm
            ? new BoundedTransactionCompletion(timingContract) : null;
        if (transactionFsm && transactionCompletion is null)
            throw new InvalidDataException("The transaction FSM did not establish a validated completion contract.");
        TransactionFsmTiming? transactionTiming = candidate.TransactionTiming;
        if (transactionFsm != (transactionTiming is not null))
            throw new InvalidDataException("Finalized transaction FSM profile and typed transaction timing disagree.");
        if (cyclicRamFsm && (ramBirSha256 is null || !Digest(ramBirSha256) ||
                memoryBirCheckpointSha256 is not null && !Digest(memoryBirCheckpointSha256)))
            throw new InvalidDataException("A cyclic RAM FSM publication requires pinned RAM BIR identity and valid checkpoint lineage.");
        CSharpHlsScheduledArchitecture? architecture = null;
        if (schedule is not null)
        {
            if (scheduledRoots is null || schedule.Certificate is not { } certificate ||
                module.Contract?.Timing is not { } timing ||
                scheduledRoots.Any(root => !module.Ports.Contains(root.Output) ||
                    root.Inputs.Any(input => !module.Ports.Contains(input))))
                throw new InvalidDataException("Scheduled architecture disagrees with the validated pipeline.");
            architecture = new(certificate.ProblemDigest, schedule.PeriodPicoseconds, timing,
                Array.AsReadOnly(schedule.Resources), scheduledRoots, certificate.Assignments);
        }
        HwSourceOrigin[] origins = module.Nodes.Select(n => n.Origin).OfType<HwSourceOrigin>().Distinct().ToArray();
        byte[] hwir = candidate.CopyHwir();
        string digest = candidate.HwirSha256;
        byte[]? rtl = candidate.CopyRtl();
        string? rtlPin = candidate.RtlSha256;
        if (approval is not null &&
            (compilation.Invocation == Guid.Empty || compilation.Invocation == approval.Invocation ||
             rtlPin is null || rtlPin != approval.RtlSha256 ||
             digest != approval.Selected.HwirSha256 ||
             architecturePin != approval.Selected.ArchitectureCheckpointSha256 ||
             hwirPin != approval.Selected.HwirCheckpointSha256 ||
             memoryBirCheckpointSha256 != approval.Selected.BirCheckpointSha256 ||
             ramBirSha256 != approval.Selected.BirSha256 || ramSharedOpcode != approval.Selected.Selection))
            throw new InvalidDataException("Ranked publication differs from the approved replay identities.");
        string? ramArchitectureLineagePin = null;
        byte[]? ramArchitectureLineage = null;
        byte[]? allocationBytes = null;
        string? ramAllocationPin = null;
        bool staged = CircuitWeave.Frontend.RamStagedPolicy.Parse(ramSharedOpcode) is not null;
        if (staged && (!cyclicRamFsm || !unifiedResult || memoryBirCheckpointSha256 is null || rtlPin is null))
            throw new InvalidDataException("Staged RAM publication requires exact checkpoint lineage and CandidateOnly RTL.");
        if (cyclicRamFsm)
        {
            if (memoryBirCheckpointSha256 is not null &&
                (architecturePin is null || !Digest(architecturePin) || hwirPin is null || !Digest(hwirPin)))
                throw new InvalidDataException("Missing RAM physical checkpoint lineage.");
            string strategy = staged ? "StagedFsm" : ramSharedOpcode is null ? "DedicatedFsm" : "TemporalSharing";
            if (compilation.Profile is not ClockedCompilationOutcome
                    { RamArchitecture: { } physical, Allocation: { } allocation, LoopBound: { } bound, Execution: { } execution } ||
                bound.Architecture != physical || allocation.BirSha256 != ramBirSha256 ||
                allocation.Opcode != ramSharedOpcode ||
                physical.BirSha256 != ramBirSha256 || physical.SharedOpcode != ramSharedOpcode ||
                physical.HwirSha256 != digest)
                throw new InvalidDataException("RAM shared functional unit does not match the declared architecture strategy.");
            if (!allocation.TryReservations(out System.Collections.Immutable.ImmutableArray<RamUnitReservation> unitReservations))
                throw new InvalidDataException("RAM unit reservations do not match the schedule.");
            // Studio can bind a single registered use to pinned HWIR. The v1/v2
            // execution map still assumes a common issue cycle after bank reads.
            if (allocation.Units.Any(unit => unit.Uses.Any(use => use.IssueOffset != 0)))
                throw new InvalidDataException("RAM allocation v1/v2 cannot publish dependent registered issues. A reader supporting per-use issue offsets is required.");
            allocationBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = staged ? "circuitweave.ram-allocation/v2" : "circuitweave.ram-allocation/v1",
                requestSha256, snapshotSha256 = parsed.SnapshotDigest,
                hwirSha256 = digest, rtlSha256 = rtlPin, allocation, metrics = physical,
                channelPools = allocation.ChannelPools(), unitReservations,
                executionMap = new RamExecutionMapV1("circuitweave.ram-execution-map/v1", execution.Phases,
                    execution.MaximumEnabledEdges, bound.Clock, bound.Enable, true),
                multiCycleUnits = staged ? (object)allocation.Units.Select(unit => new
                {
                    unit.Id, unit.Opcode, unit.Timing, resultRegister = unit.OutputWire(),
                    uses = unit.Uses.Select(use => new
                    {
                        use.Result, launch = allocation.LaunchPhase(use.Phase),
                        issue = allocation.IssuePhase(use),
                        capture = allocation.IssuePhase(use) + unit.Timing!.ResultLatency - 1,
                        commit = use.Phase
                    })
                }) : RamMultiCycleUnitV1.FromPlan(allocation)
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            ramAllocationPin = Sha(allocationBytes);
            ramArchitectureLineage = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = staged ? "circuitweave.ram-architecture-lineage/v2" : "circuitweave.ram-architecture-lineage/v1",
                profile = HwClockedProfiles.TransactionFsm,
                ramBirSha256,
                strategy,
                architectureCheckpointSha256 = architecturePin,
                hwirCheckpointSha256 = hwirPin,
                sharedOpcode = ramSharedOpcode,
                requestSha256,
                snapshotSha256 = parsed.SnapshotDigest,
                hwirSha256 = digest,
                rtlSha256 = rtlPin
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            ramArchitectureLineagePin = Sha(ramArchitectureLineage);
        }
        var evidence = new
        {
            schema = candidate.Temporal is not null ? "circuitweave.csharp-hls-temporal-candidate/v1" :
                transactionFsm ? (scalarClockedVariant ? "circuitweave.csharp-hls-scalar-fsm-candidate/v1" :
                    "circuitweave.csharp-hls-ram-transaction-fsm-candidate/v1") :
                ram is not null ? "circuitweave.csharp-hls-ram-candidate/v1" :
                schedule is not null ? "circuitweave.csharp-hls-scheduled-candidate/v1" :
                direct is null ? "circuitweave.csharp-hls-transition-candidate/v1" :
                "circuitweave.csharp-hls-packed-transition-candidate/v1", status = "CandidateOnly",
            requestSha256, snapshotSha256 = parsed.SnapshotDigest, captureSha256 = request.CaptureSha256,
            companionSha256 = request.Companion.Sha256, producerImageSha256, producerSourceSnapshotSha256,
            captureReceiptSha256 = captureSupplements.SingleOrDefault(a => a.Id == "csc-capture-binding")?.Sha256,
            matchedPackedStateSha256 = captureSupplements.SingleOrDefault(a => a.Id == "packed-state-selection")?.Sha256,
            profileId = candidate.Temporal is not null ? HwClockedProfiles.Temporal :
                transactionFsm ? HwClockedProfiles.TransactionFsm :
                ram is not null ? CSharpHlsRamTransitionV1.Profile :
                schedule is not null ? HwClockedProfiles.FixedPipeline :
                direct is null ? CSharpHlsTransitionV1.Profile : CSharpHlsPackedTransitionV1.Profile,
            transition = (object?)ram ?? (object?)direct ?? transition, writes,
            scheduleSha256, constraintsSha256,
            latencyCycles = module.Contract!.Timing.LatencyCycles,
            initiationInterval = module.Contract.Timing.InitiationInterval,
            timingSemantics = transactionFsm
                ? "Legacy timing values are ceilings. The transaction completion contract describes variable duration in enabled edges."
                : null,
            completionSignal = transactionCompletion?.CompletionSignal,
            transactionCompletion,
            transactionTiming = transactionTiming is null ? null : CSharpHlsCompilationResult.TransactionTimingWire(transactionTiming),
            hwirSha256 = digest, validatorDigest = design.CanonicalDigest,
            rtl = rtl is null ? "NotRun" : "CandidateOnly", rtlSha256 = rtlPin,
            emitter = rtl is null ? null : "managed-clocked-systemverilog/v1",
            verification = "NotRun", independentlyVerified = false
        };
        byte[] record = JsonSerializer.SerializeToUtf8Bytes(evidence,
            direct is null ? new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase } :
                CSharpHlsPackedTransitionV1.Wire);
        if (transactionTiming is null || memoryBirCheckpointSha256 is not null)
        {
            JsonObject evidenceObject = System.Text.Json.Nodes.JsonNode.Parse(record) as System.Text.Json.Nodes.JsonObject ??
                throw new InvalidDataException("Transition provenance is not a JSON object.");
            if (transactionTiming is null)
            {
                evidenceObject.Remove("transactionTiming");
                evidenceObject.Remove("transactionCompletion");
            }
            if (memoryBirCheckpointSha256 is not null)
                evidenceObject["memoryBirCheckpointSha256"] = memoryBirCheckpointSha256;
            record = JsonSerializer.SerializeToUtf8Bytes(evidenceObject);
        }
        PinnedRoslynMethodDeclarationV1[]? packedMethods = direct is null ? null :
            parsed.Inputs!.GetSourceMethodDeclarations(includePropertyAccessors: true).ToArray();
        List<StudioSupplementArtifact> supplements = [
            .. captureSupplements,
            .. CreateSourceSupplements(request, parsed, origins, packedMethods),
            new("transition-design", StudioArtifactKind.HardwareIr, "transition.hwir.json", hwir, digest),
            new("transition-provenance", StudioArtifactKind.CandidateRunProvenance,
                "transition-provenance.json", record, Sha(record))];
        string? rankingPin = null;
        if (approval is not null)
        {
            byte[] ranking = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.ram-ranking-lineage/v1", approval.ReportSha256,
                searchInvocation = approval.Invocation, replayInvocation = compilation.Invocation,
                requestSha256, snapshotSha256 = parsed.SnapshotDigest, producerImageSha256,
                producerSourceSnapshotSha256, approval.Selected, approval.RtlSha256,
                approval.Priorities, approval.Objectives, approval.Constraints,
                verification = "NotRun", targetMeasurements = "NotRun", policy = "NotEstablished"
            }, JsonSerializerOptions.Web);
            rankingPin = Sha(ranking);
            supplements.Add(new("ram-ranking-lineage", StudioArtifactKind.CandidateRunProvenance,
                "ram-ranking-lineage.json", ranking, rankingPin));
        }
        string? boundPin = null;
        if (compilation.Profile is ClockedCompilationOutcome { LoopBound: { } loopCertificate })
        {
            if (ramArchitectureLineagePin is null || ramBirSha256 != loopCertificate.Loop.BirSha256 ||
                loopCertificate.RequestSha256 != requestSha256 || loopCertificate.SnapshotSha256 != parsed.SnapshotDigest ||
                loopCertificate.HwirSha256 != digest || loopCertificate.RtlSha256 != rtlPin ||
                compilation.Profile is not ClockedCompilationOutcome { Allocation: { } loopAllocation } ||
                loopAllocation.MaximumEnabledEdges(loopCertificate.Loop.MaximumEnabledEdges) != transactionTiming?.MaximumEnabledEdges)
                throw new InvalidDataException("Transaction control witness differs from the pinned candidate.");
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                certificate = loopCertificate, architectureLineageSha256 = ramArchitectureLineagePin, allocationSha256 = ramAllocationPin
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            boundPin = Sha(payload);
            supplements.Add(new("ram-loop-bound", StudioArtifactKind.CandidateRunProvenance,
                "ram-loop-bound.json", payload, boundPin));
        }
        if (cyclicRamFsm && boundPin is null)
            throw new InvalidDataException("A cyclic RAM FSM publication requires a validated loop-bound witness.");
        string? candidateReviewPinSha256 = null;
        if (_ramCandidatePin)
        {
            if (approval is not null || !staged || !unifiedResult ||
                (object)compilation is not CompilationResult<ClockedCompilationOutcome> typed ||
                typed.Invocation == Guid.Empty || typed.Profile.Allocation is null || typed.Profile.LoopBound is null ||
                ramAllocationPin is null || boundPin is null || rtlPin is null ||
                typed.HwirSha256 != digest || typed.Profile.Candidate?.RtlSha256 != rtlPin ||
                typed.RequestSha256 != requestSha256 || typed.SnapshotSha256 != parsed.SnapshotDigest)
                throw new InvalidDataException("Candidate review pin requires the exact unranked final RAM compilation.");
            byte[] pin = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = RamCandidatePinFormat, compilerInvocation = typed.Invocation.ToString("D"),
                candidateSha256 = RamEvidenceImport.CandidateDigest(typed), requestSha256,
                snapshotSha256 = typed.SnapshotSha256, hwirSha256 = digest, rtlSha256 = rtlPin,
                allocationSha256 = ramAllocationPin, loopBoundSha256 = boundPin
            });
            if (pin.Length > 4096) throw new InvalidDataException("RAM candidate review pin exceeds its byte budget.");
            candidateReviewPinSha256 = Sha(pin);
            supplements.Add(new(RamCandidatePinArtifact, StudioArtifactKind.CandidateRunProvenance,
                RamCandidatePinArtifact + ".json", pin, candidateReviewPinSha256));
        }
        if (allocationBytes is not null)
            supplements.Add(new("ram-allocation", StudioArtifactKind.CandidateRunProvenance,
                "ram-allocation.json", allocationBytes, ramAllocationPin!));
        if (ramArchitectureLineage is not null)
            supplements.Add(new("ram-architecture-lineage", StudioArtifactKind.CandidateRunProvenance,
                "ram-architecture-lineage.json", ramArchitectureLineage, ramArchitectureLineagePin!));
        string? allocationPin = null;
        if (candidate.Temporal is { } temporal)
        {
            if (!unifiedResult || schedule is not null || ram is not null ||
                !scalarClockedVariant && temporal.Opcode != _temporalUnit || temporal.Timing != module.Contract?.Timing ||
                design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.Temporal)
                throw new InvalidDataException("Temporal binding differs from the requested candidate.");
            byte[] allocation = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.temporal-allocation/v1", requestSha256,
                hwirSha256 = digest, validatorDigest = design.CanonicalDigest, temporal,
                capturePhase = 0, commitPhase = temporal.Timing.LatencyCycles - 1,
                capacity = 1, occupancyCycles = 1, issueInterval = 1, resultLatencyCycles = 1
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            allocationPin = Sha(allocation);
            supplements.Add(new("temporal-allocation", StudioArtifactKind.CandidateRunProvenance,
                "temporal-allocation.json", allocation, allocationPin));
        }
        string? scalarLineagePin = null;
        string? scalarInterfacePin = null;
        if (scalarClockedVariant)
        {
            StudioSupplementArtifact? interfaceArtifact = captureSupplements.SingleOrDefault(a => a.Id == "clocked-interface-constraints");
            if (graph is null || interfaceArtifact is null || !transactionFsm && candidate.Temporal is null)
                throw new InvalidDataException("Missing scalar clocked architecture lineage or interface constraints.");
            scalarInterfacePin = interfaceArtifact.Sha256;
            byte[] lineage = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.scalar-clocked-lineage/v1", graph.InputsId, graph.SemanticId, graph.BirId,
                graph.Roots, profileId = evidence.profileId, requestSha256, hwirSha256 = digest, rtlSha256 = rtlPin,
                interfaceConstraintsSha256 = interfaceArtifact.Sha256, provenanceSha256 = Sha(record)
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            scalarLineagePin = Sha(lineage);
            supplements.Add(new("scalar-clocked-lineage", StudioArtifactKind.CandidateRunProvenance,
                "scalar-clocked-lineage.json", lineage, scalarLineagePin));
        }
        if (direct is not null)
            supplements.Add(new("packed-transition", StudioArtifactKind.CandidateRunProvenance,
                "packed-transition.json", Convert.FromBase64String(request.Companion.Base64), request.Companion.Sha256));
        if (ram is not null)
            supplements.Add(new("ram-transition", StudioArtifactKind.CandidateRunProvenance,
                "ram-transition.json", Convert.FromBase64String(request.Companion.Base64), request.Companion.Sha256));
        if (rtl is not null)
            supplements.Add(new("transition-rtl", StudioArtifactKind.SystemVerilog, "transition.sv", rtl, rtlPin!));
        CSharpHlsCompanionRootV1? root = parsed.SelectedRoot;
        PackedStateSelectionV1? selection = direct?.Selection;
        if (root is not null || selection is not null || ram is not null)
        {
            // Catalog identity follows the selected declaration across runs. Exact source and
            // generated artifact bytes are separately pinned by the entry and the snapshot.
            string rootId = root?.RootId ?? (selection is null ? "ram-" : "packed-") +
                Sha(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    assembly = selection?.AssemblyName ?? ram!.AssemblyName,
                    selector = request.Root,
                    stateOrdinal = selection?.StateOrdinal,
                    refKind = selection?.StateRefKind.ToString()
                }));
            CSharpHlsSourceHwirRootIdentityV1? packedRoot = null;
            (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) mapping = ("Unmapped", [], 0);
            if (selection is not null && module.Origin is { Role: HwSourceRole.Primary,
                    SpanStart: int start, SpanLength: int length } declaration &&
                declaration.Path == selection.SourcePath && declaration.Assembly == selection.AssemblyName &&
                writes.Count > 0 && writes.All(w => w.RootId == selection.MethodDocumentationId &&
                    w.SymbolDigest == declaration.IdentityDigest))
            {
                packedRoot = new(selection.SourcePath, selection.SourceSha256, start, length,
                    declaration.Type + "." + declaration.Member, declaration.IdentityDigest);
                // Parameterless getters have no parentheses in Roslyn documentation IDs.
                ILookup<(string AssemblyName, string, string), PinnedRoslynMethodDeclarationV1> members = packedMethods!.Where(m => m.MemberId.StartsWith("M:", StringComparison.Ordinal))
                    .ToLookup(m => (m.AssemblyName, m.RelativePath.Replace('\\', '/'),
                        m.MemberId.IndexOf('(') is int p && p > 2 ? m.MemberId[2..p] : m.MemberId[2..]));
                IEnumerable<HwSourceOrigin> indexedOrigins = origins.Append(declaration).Where(o =>
                    o.SpanStart is int start && o.SpanLength is int length &&
                    members[(o.Assembly, o.Path, o.Type + "." + o.Member)].Count(m =>
                        start >= m.DeclarationSpan.Start && (long)start + length <= m.DeclarationSpan.End) == 1);
                mapping = BuildSourceHwirMappings(request, design, indexedOrigins, hwir, digest, packedRoot);
            }
            CSharpHlsDesignIndexEntryV1 entry = new CSharpHlsDesignIndexEntryV1(rootId, "CandidateHwirPublished", "CWHLS0000",
                "Transition HWIR candidate validated.", ram?.SymbolSha256 ?? packedRoot?.SymbolIdentitySha256,
                root?.SourcePath ?? selection?.SourcePath ?? ram?.SourcePath,
                root?.SourceSha256 ?? selection?.SourceSha256 ?? ram?.SourceSha256,
                root?.DeclarationStart ?? packedRoot?.DeclarationStart,
                root?.DeclarationLength ?? packedRoot?.DeclarationLength, module.Name,
                "transition-design", digest, digest, design.CanonicalDigest,
                RtlStatus: rtl is null ? "NotRun" : "CandidateOnly", RtlMapping: "Unmapped",
                RtlArtifactId: rtl is null ? null : "transition-rtl", RtlArtifactSha256: rtlPin,
                RtlCode: rtl is null ? "CWHLS2102" : "CWHLS0000",
                RtlMessage: rtl is null ? "Managed RTL was not requested." : "Managed RTL candidate emitted.",
                Diagnostics: BoundDiagnostics(design.Diagnostics, out bool truncated), DiagnosticsTruncated: truncated,
                SourceHwirMappingStatus: mapping.Status, SourceHwirMappings: mapping.Rows,
                SourceHwirMappingsOmitted: mapping.Omitted);
            CSharpHlsDesignIndexV1 index = new CSharpHlsDesignIndexV1(CSharpHlsDesignIndexCodecV1.Schema,
                parsed.SnapshotDigest!, request.Companion.Sha256, rootId, [entry]);
            CSharpHlsRtlLocationMapV1 locationMap = BuildRtlLocationMap(parsed.SnapshotDigest!,
                request.Companion.Sha256, [entry]);
            byte[] locationMapBytes = CSharpHlsRtlLocationMapCodecV1.Serialize(locationMap);
            supplements.Add(new(CSharpHlsRtlLocationMapCodecV1.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, CSharpHlsRtlLocationMapCodecV1.FileName,
                locationMapBytes, Sha(locationMapBytes)));
            byte[] indexBytes = CSharpHlsDesignIndexCodecV1.SerializeTransition(index);
            supplements.Add(new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                "csharp-hls-design-index.json", indexBytes, Sha(indexBytes)));
        }
        CompilationStageRecord[] stages = Enum.GetValues<CompilationStage>().Select(stage => stage switch
        {
            // Schedule validation checks timing and dependencies. The resolved scalar
            // companion supplies source intent only, with no verified binding lock.
            CompilationStage.BindingAuthorization when schedule is not null || scalarClockedVariant =>
                new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                    "Scheduled research candidate. No independent binding authorization."),
            CompilationStage.BindingAuthorization when direct is not null || ram is not null =>
                new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                    "Explicit source contract only. No independent binding authorization."),
            CompilationStage.BindingAuthorization or CompilationStage.SymbolResolution or
            CompilationStage.SourceAdmission or CompilationStage.HardwareIrValidation =>
                new CompilationStageRecord(stage, CompilationStageStatus.Completed,
                    ram is not null ? "RAM ports and arbitration derived from pinned source operations." :
                    schedule is not null ? "Pipeline constructed from a verified schedule certificate." :
                    direct is null ? "Explicit next-state equations resolved from pinned scalar companions." :
                    "Next-state values derived from one explicitly bound packed-state method."),
            CompilationStage.RtlEmission when rtl is not null =>
                new CompilationStageRecord(stage, CompilationStageStatus.Completed, "Managed clocked RTL candidate emitted."),
            _ => new CompilationStageRecord(stage, CompilationStageStatus.NotRun,
                "Outside the synchronous candidate publication.")
        }).ToArray();
        string? fixedBindingsPin = null;
        if (includeFixedBindings)
        {
            if (schedule is null || graph is null || variant?.Profile.PhysicalBindings is not { } bindings ||
                variant.HwirSha256 != digest)
                throw new InvalidDataException("Missing fixed bindings for the validated scheduled candidate.");
            byte[] mapping = bindings.EncodeCompositionV4(requestSha256, parsed.SnapshotDigest!, graph.BirId);
            using JsonDocument mappingDocument = JsonDocument.Parse(mapping);
            if (mappingDocument.RootElement.GetProperty("hwirSha256").GetString() != digest)
                throw new InvalidDataException("Fixed bindings differ from the published HWIR.");
            fixedBindingsPin = Sha(mapping);
            supplements.Add(new("fixed-bindings", StudioArtifactKind.CandidateRunProvenance,
                "fixed-bindings.json", mapping, fixedBindingsPin));
        }
        if (includeRamGraph && (!cyclicRamFsm || !unifiedResult || rtlPin is null ||
            memoryBirCheckpointSha256 is null || architecturePin is null || hwirPin is null ||
            candidate.HwirSha256 != digest || ramArchitectureLineagePin is null))
            throw new InvalidDataException("RAM graph v2 requires exact published transaction HWIR lineage.");
        if (includeScheduledGraph && (fixedBindingsPin is null || root is null))
            throw new InvalidDataException("Scheduled graph requires the indexed fixed pipeline candidate.");
        string? lineagePin = null;
        if (variant is not null && graph is not null)
        {
            var inventory = supplements.OrderBy(a => a.Id, StringComparer.Ordinal).Select(a => new { a.Id, a.Sha256 });
            CompilerStageGraph publicationStages = variant.Profile.Stages.ForPublication(requestSha256, Sha(record),
                "CandidateOnly/v1", Sha(JsonSerializer.SerializeToUtf8Bytes(inventory)));
            byte[] lineage = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.scheduled-lineage/v1", graph.InputsId, graph.SemanticId, graph.BirId,
                graph.Roots, variant.Profile.ArchitectureId, schedule!.DedicatedForwarding, variant.Profile.Values, variant.Profile.ConditionalUnits, Stages = publicationStages,
                candidate.HwirSha256, candidate.RtlSha256, scheduleSha256, requestSha256,
                EvidenceSha256 = Sha(record)
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            lineagePin = Sha(lineage);
            supplements.Add(new("scheduled-lineage", StudioArtifactKind.CandidateRunProvenance,
                "scheduled-lineage.json", lineage, lineagePin));
        }
        StudioCompilerPublicationRequest publication = new StudioCompilerPublicationRequest("transition-" + requestSha256[..24] +
            (publicationSuffix is null ? "" : "-" + publicationSuffix),
            "C# transition " + (schedule?.ModuleName ?? direct?.ModuleName ?? transition?.ModuleName ?? module.Name), "transition-" + digest[..24], design,
            new HwTargetDescription(request.Target.Name, request.Target.Family, request.Target.Backend),
            stages, Supplements: supplements, SourceDigest: parsed.SnapshotDigest,
            ExpectedManifestSha256: expectedManifestSha256, RequireMissingManifest: requireMissingManifest)
        {
            IncludeStructuralGraph = includeScheduledGraph || includeRamGraph,
            StructuralGraphFormat = includeScheduledGraph || includeRamGraph ? StudioVisualizationSchemas.GraphV2 : StudioVisualizationSchemas.Graph,
            StructuralGraphRootArtifactId = includeScheduledGraph || includeRamGraph ? "transition-design" : null
        };
        string PrepareResponse(CSharpHlsCompilationResult compiled)
        {
            if (candidateReviewPinSha256 is not null &&
                (compiled.Domain.Invocation != compilation.Invocation ||
                 compiled.ArtifactSha(RamCandidatePinArtifact) != candidateReviewPinSha256))
                throw new InvalidDataException("Published RAM candidate review pin differs from the original compilation.");
            StudioPublicationReceipt receipt = compiled.Publication;
            if (variant is not null)
            {
                if (variant.Outcome != CompilerOutcome.CandidateOnly || variant.SnapshotSha256 != compiled.SnapshotSha256 ||
                    variant.RequestSha256 != compiled.RequestSha256 || variant.Profile.Candidate != candidate ||
                    variant.Artifacts.Any(a => compiled.ArtifactSha(a.Id) != a.Sha256) ||
                    lineagePin is null || compiled.ArtifactSha("scheduled-lineage") != lineagePin ||
                    fixedBindingsPin is not null && compiled.ArtifactSha("fixed-bindings") != fixedBindingsPin ||
                    compiled.ArtifactSha("transition-provenance") != Sha(record))
                    throw new InvalidDataException("Scheduled lineage differs from the candidate.");
            }
            if (allocationPin is not null && (compiled.ArtifactSha("temporal-allocation") != allocationPin ||
                compiled.ArtifactSha("transition-provenance") != Sha(record) ||
                compiled.ArtifactSha("transition-design") != digest))
                throw new InvalidDataException("Published temporal allocation differs from its candidate.");
            if (scalarLineagePin is not null && (compiled.ArtifactSha("scalar-clocked-lineage") != scalarLineagePin ||
                compiled.ArtifactSha("clocked-interface-constraints") != scalarInterfacePin))
                throw new InvalidDataException("Scalar clocked architecture lineage differs from its publication.");
            if (transactionFsm && (compiled.ArtifactSha("transition-provenance") != Sha(record) ||
                compiled.ArtifactSha("transition-design") != digest))
                throw new InvalidDataException("Published transaction timing differs from its candidate.");
            if ((cyclicRamFsm && boundPin is null) ||
                boundPin is not null && compiled.ArtifactSha("ram-loop-bound") != boundPin)
                throw new InvalidDataException("Published transaction loop witness differs from its candidate.");
            if (cyclicRamFsm && (ramAllocationPin is null || compiled.ArtifactSha("ram-allocation") != ramAllocationPin))
                throw new InvalidDataException("Published RAM allocation differs from its candidate.");
            if (cyclicRamFsm && ramArchitectureLineagePin is null ||
                ramArchitectureLineagePin is not null &&
                (compiled.ArtifactSha("ram-architecture-lineage") != ramArchitectureLineagePin ||
                 compiled.ArtifactSha("transition-design") != digest || compiled.HwirSha256 != digest))
                throw new InvalidDataException("Published RAM architecture lineage differs from its finalized design.");
            if (scheduleSha256 is not null && compiled.ArtifactSha("retained-schedule") != scheduleSha256 ||
                constraintsSha256 is not null && compiled.ArtifactSha("schedule-constraints") != constraintsSha256 ||
                rtlPin is not null && compiled.ArtifactSha("transition-rtl") != rtlPin)
                throw new InvalidDataException("Transition schedule or RTL pin differs from the publication.");
            if (approval is not null)
            {
                if (!staged || compiled.Domain.Invocation != compilation.Invocation ||
                    compiled.ArtifactSha("ram-ranking-lineage") != rankingPin)
                    throw new InvalidDataException("Missing exact ranking lineage in staged publication.");
                string inner = compiled.SerializeRamV2(request, producerImageSha256, producerSourceSnapshotSha256,
                    new(ramSharedOpcode!, ramBirSha256!, memoryBirCheckpointSha256!, architecturePin!, hwirPin!,
                        digest, rtlPin!, ramAllocationPin!, ramArchitectureLineagePin!));
                using JsonDocument document = JsonDocument.Parse(inner);
                return JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.ram-ranked-publication/v1", status = "CandidateOnly",
                    approval.ReportSha256, searchInvocation = approval.Invocation,
                    replayInvocation = compilation.Invocation, rankingLineageSha256 = rankingPin,
                    receipt.ManifestSha256, compilation = document.RootElement
                }, JsonSerializerOptions.Web);
            }
            if (staged)
                return compiled.SerializeRamV2(request, producerImageSha256, producerSourceSnapshotSha256,
                    new(ramSharedOpcode!, ramBirSha256!, memoryBirCheckpointSha256!, architecturePin!, hwirPin!,
                        digest, rtlPin!, ramAllocationPin!, ramArchitectureLineagePin!));
            if (unifiedResult)
                return compiled.SerializeV1(request, producerImageSha256,
                    producerSourceSnapshotSha256);
            return JsonSerializer.Serialize(new { status = "CandidateOnly", code = "CWHLS0000",
                publication = receipt.StableManifestPath, studioSnapshot = receipt.SnapshotDigest,
                snapshotDigest = compiled.SnapshotSha256, hwirSha256 = compiled.HwirSha256,
                requestSha256 = compiled.RequestSha256, scheduleSha256, constraintsSha256,
                publicationStatus = receipt.Status.ToString(), provenanceSha256 = compiled.ArtifactSha("transition-provenance"),
                rtlEmitted = rtl is not null, rtlSha256 = rtlPin, independentlyVerified = false });
        }
        return await CSharpHlsPublicationService.PublishAsync(publication, workspace, requestSha256, request.Companion.Sha256,
            "transition-design", digest, new ClockedProfileResult(evidence.profileId, architecture, variant?.Profile,
                transactionCompletion, transactionTiming), compilation.Invocation, PrepareResponse, _token,
            isVariantSetChild ? null : _authorizePublicationClaim, _useStreamReceipt).ConfigureAwait(false);
    }
}
