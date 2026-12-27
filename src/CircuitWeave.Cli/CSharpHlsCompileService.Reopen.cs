#if BRIDGE_PROJECT_PIN_V1
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;

namespace CircuitWeave.Cli;

/// <summary>Historical pins at admission. This view grants no lease or publication rights.</summary>
public sealed record ReopenedProjectIdentity(string RunId, CoreHlsProjectPinV1 ApprovedRevision,
    CoreHlsProjectReusePinsV1 Inputs)
{
    public bool HasFreshCscEvidence => false;
}

#if BRIDGE_PROTECTED_DEPLOYMENT_V1
/// <summary>Recovery information only. Neither an acknowledgement nor permission to replay a write.</summary>
public sealed record UnconfirmedWorkspaceAdvance(long ProposedGeneration, string ProposedLedgerSha256,
    CoreHlsProjectPinV1? ObservedRevision, bool MatchesProposal)
{
    public long? PreviousGeneration { get; internal init; }
    public string? PreviousLedgerSha256 { get; internal init; }

    public string ObservedHead => ObservedRevision is null ? "Unavailable" :
        MatchesProposal ? "ProposedHead" :
        PreviousGeneration is null || PreviousLedgerSha256 is null ? "PriorHeadUnavailable" :
        ObservedRevision.Generation == PreviousGeneration && ObservedRevision.LedgerSha256 == PreviousLedgerSha256
            ? "PreviousHead" : "DifferentHead";
}
#endif

/// <summary>Exact scalar resume selection. The deployment supplies the HB authority,
/// producer pins and private stage directory separately.</summary>
public sealed record ScalarResumeInputV1(string RequestSha256, string SemanticStageSha256,
    string BirStageSha256, CompilerStep Stop, ReadOnlyMemory<byte> Schedule, string ScheduleSha256)
{
    private sealed record Wire(string Schema, string RequestSha256, string SemanticStageSha256,
        string BirStageSha256, string Stop, byte[] ScheduleBase64, string ScheduleSha256);

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 2,
        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    internal static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    internal bool Compatible => Pin(RequestSha256) && Pin(SemanticStageSha256) && Pin(BirStageSha256) &&
        SemanticStageSha256 != BirStageSha256 && Pin(ScheduleSha256) && Schedule.Length is >= 1 and <= 1024 * 1024 &&
        Stop is CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl;

    /// <summary>Encodes a selection for Host approval without granting execution authority.</summary>
    public byte[] Encode()
    {
        if (!Compatible)
            throw new InvalidDataException("Invalid scalar stage prefix or schedule size.");

        byte[] schedule = Schedule.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(schedule)) != ScheduleSha256)
            throw new InvalidDataException("Invalid scalar schedule pin.");

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(
            new Wire("circuitweave.scalar-resume-input/v1", RequestSha256, SemanticStageSha256,
                BirStageSha256, Stop.ToString().ToLowerInvariant(), schedule, ScheduleSha256), Strict);
        if (bytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("Scalar resume selection exceeds the Host input limit.");
        return bytes;
    }

    /// <summary>Decode only an independently pinned selection. Credentials, store paths and
    /// execution authority remain separate Host inputs. Resume rechecks the schedule after copying it.</summary>
    public static ScalarResumeInputV1 ReadPinned(ReadOnlySpan<byte> payload, string approvedSha256)
    {
        if (payload.Length is < 1 or > 2 * 1024 * 1024 || !Pin(approvedSha256))
            throw new InvalidDataException("Invalid scalar resume selection size or pin.");
        var owned = payload.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != approvedSha256)
            throw new InvalidDataException("Scalar resume selection differs from the approved bytes.");
        var wire = JsonSerializer.Deserialize<Wire>(owned, Strict);
        if (wire is not { Schema: "circuitweave.scalar-resume-input/v1" })
            throw new InvalidDataException("Incompatible scalar resume input.");
        var stop = wire.Stop switch
        {
            "schedule" => CompilerStep.Schedule, "hwir" => CompilerStep.Hwir, "rtl" => CompilerStep.Rtl,
            _ => throw new InvalidDataException("Unsupported scalar resume stop.")
        };
        var result = new ScalarResumeInputV1(wire.RequestSha256, wire.SemanticStageSha256, wire.BirStageSha256,
            stop, wire.ScheduleBase64, wire.ScheduleSha256);
        if (!result.Compatible || Convert.ToHexStringLower(SHA256.HashData(result.Schedule.Span)) != result.ScheduleSha256)
            throw new InvalidDataException("Invalid scalar stage prefix or schedule pin.");
        return result;
    }
}

/// <summary>Historical admission and stage bytes only. No live handles or ownership tokens travel on the wire.</summary>
public sealed record ReopenedStageReceiptV1(string RunId, CoreHlsProjectPinV1 ApprovedRevision,
    CoreHlsProjectReusePinsV1 Inputs, string RequestSha256, string? TransitionSha256,
    string Format, string Stop, Guid Invocation, string SnapshotSha256, string Status,
    string? HwirSha256, string? RtlSha256, bool PartialHwir, string PayloadSha256, string PayloadBase64)
{
    public string Schema => "circuitweave.reopened-stage/v1";
    public bool HasFreshCscEvidence => false;
    public string Publication => "NotRun";
    public string Verification => "NotRun";
    public string? CompositionSha256 { get; internal init; }
    public string? CompositionBase64 { get; internal init; }
    public int? CompositionBytes { get; internal init; }

    public byte[] Encode()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, JsonSerializerOptions.Web);
        if (bytes.Length > 1024 * 1024) throw new InvalidDataException("Reopened stage exceeds the Host transport limit.");
        return bytes;
    }
}

public sealed partial class CSharpHlsCompileService
{
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
    /// <summary>Called inside the protected Host. Only HB verifies governance and opens the input handles.
    /// The caller retains responsibility for process isolation and write exclusion.</summary>
    public static async Task<CSharpHlsCompileResponse> ResumeApprovedAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsExecutionChallengeV1 challenge,
        ReadOnlyMemory<byte> statement, string statementSha256, string governanceKeySha256,
        ReadOnlyMemory<byte> governanceSpki, ReadOnlyMemory<byte> signature,
        string bridgeCommit, string coreCommit, ReadOnlyMemory<byte> manifest,
        string executorPath, string probePath, string compilerPath,
        CoreHlsProjectPinV1 revision, CoreHlsProjectReusePinsV1 approved, string currentSelectionSha256,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string,string> hostOptions,
        ReadOnlyMemory<byte> scalarInput, string? scalarInputSha256,
        CoreHlsTransitionV1? transition, string? transitionSha256, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (transition is null ? transitionSha256 is not null || scalarInputSha256 is null :
                !scalarInput.IsEmpty || scalarInputSha256 is not null || !ScalarResumeInputV1.Pin(transitionSha256))
                return RefuseReuse("Incompatible");
#if !BRIDGE_TRANSITION_REUSE_V1
            if (transition is not null) return RefuseReuse("Incompatible");
#endif
            var selection = transition is null ? ScalarResumeInputV1.ReadPinned(scalarInput.Span, scalarInputSha256!) : null;
            if (selection is not null && selection.RequestSha256 != approved.RequestSha256)
                return RefuseReuse("Incompatible");
            HardwareBridgeStageRetention.VerifyCaptureAssembly(token);
            using var inputs = CoreHlsCaptureEngineV1.AcquireApprovedInputLease(challenge, statement,
                statementSha256, governanceKeySha256, governanceSpki.Span, signature.Span, bridgeCommit,
                coreCommit, manifest, approved.ManifestSha256, executorPath, probePath, compilerPath, token);
            var result = await ReopenCoreAsync(engine, challenge.Deployment, revision, approved,
                currentSelectionSha256, inputs, context, workspace, hostOptions, transition, transitionSha256,
                token, selection, allowScalarMapping: true).ConfigureAwait(false);
            if (result.ReopenedStage is not null)
            {
                inputs.CheckLive();
                token.ThrowIfCancellationRequested();
                if (result.ReopenedStageDeadline is not { } deadline || DateTimeOffset.UtcNow >= deadline)
                    return RefuseReuse("AuthorityUnavailable");
            }
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or JsonException or CryptographicException)
        { return RefuseReuse("Untrusted"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        { return RefuseReuse("AuthorityUnavailable"); }
    }
#endif

    private static CSharpHlsCompileResponse RefuseReuse(string reason) => new(CompilerOutcome.Refused,
        JsonSerializer.Serialize(new
        {
            schema = "circuitweave.project-reuse-refusal/v1", status = "Refused",
            code = "CWHLS3001", reasonCode = reason, hasFreshCscEvidence = false,
            publication = "NotRun", verification = "NotRun"
        }), true);

    /// <summary>Borrow the host's verified engine and current input lease. The caller
    /// keeps both alive and protects the runtime and input directories through completion.
    /// Only HB issues, renews and releases the temporary run. No fresh Csc observation
    /// or publication authority is transferred by reopening a retained project.</summary>
    public static Task<CSharpHlsCompileResponse> CompileReopenedAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        CancellationToken token = default) =>
        ReopenCoreAsync(engine, deployment, approvedRevision, approved, currentSelectionSha256, inputs,
            context, workspace, options, null, null, token);

    /// <summary>Delivers the exact reopened receipt to an in-process consumer before releasing the temporary run.</summary>
    public static Task<CSharpHlsCompileResponse> CompileReopenedAndDeliverAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        Func<CSharpHlsCompileResponse, DateTimeOffset, Action, CancellationToken, Task<bool>> consume,
        CancellationToken token = default) =>
        ReopenCoreAsync(engine, deployment, approvedRevision, approved, currentSelectionSha256, inputs,
            context, workspace, options, null, null, token,
            consume: consume ?? throw new ArgumentNullException(nameof(consume)));

    /// <summary>Resumes the approved scalar selection and delivers its receipt under the same retained lease.</summary>
    public static Task<CSharpHlsCompileResponse> ResumeScalarAndDeliverAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> hostOptions,
        ScalarResumeInputV1 selection,
        Func<CSharpHlsCompileResponse, DateTimeOffset, Action, CancellationToken, Task<bool>> consume,
        CancellationToken token = default) =>
        ReopenCoreAsync(engine, deployment, approvedRevision, approved, currentSelectionSha256, inputs,
            context, workspace, hostOptions, null, null, token,
            resume: selection ?? throw new ArgumentNullException(nameof(selection)),
            consume: consume ?? throw new ArgumentNullException(nameof(consume)));

#if BRIDGE_TRANSITION_REUSE_V1
    /// <summary>Reopen an independently approved state transition. Only unpublished HWIR or RTL is returned.</summary>
    public static Task<CSharpHlsCompileResponse> CompileReopenedTransitionAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, CoreHlsTransitionV1 transition, string expectedTransitionSha256,
        string workspace, IReadOnlyDictionary<string, string> options, CancellationToken token = default) =>
        ReopenCoreAsync(engine, deployment, approvedRevision, approved, currentSelectionSha256, inputs,
            context, workspace, options, transition ?? throw new ArgumentNullException(nameof(transition)),
            expectedTransitionSha256, token);
#endif

    /// <summary>Compatible fixed-pipeline resume with a frozen schedule and no file handoff.
    /// No implicit capture, publication, policy promotion or external solver.</summary>
    public static Task<CSharpHlsCompileResponse> ResumeScalarAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> hostOptions,
        ScalarResumeInputV1 selection, CancellationToken token = default) =>
        ReopenCoreAsync(engine, deployment, approvedRevision, approved, currentSelectionSha256, inputs,
            context, workspace, hostOptions, null, null, token,
            selection ?? throw new ArgumentNullException(nameof(selection)));

    private static async Task<CSharpHlsCompileResponse> ReopenCoreAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        CoreHlsTransitionV1? transition, string? transitionPin, CancellationToken token, ScalarResumeInputV1? resume = null,
        bool allowScalarMapping = false,
        Func<CSharpHlsCompileResponse, DateTimeOffset, Action, CancellationToken, Task<bool>>? consume = null)
    {
        static CSharpHlsCompileResponse Refuse(string reason) => RefuseReuse(reason);
        try
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(engine);
            ArgumentNullException.ThrowIfNull(approved);
            ArgumentNullException.ThrowIfNull(approvedRevision);
            var frozen = new Dictionary<string, string>(options, StringComparer.Ordinal);
            byte[]? schedule = null;
            if (resume is not null)
            {
                if (!resume.Compatible || approved.RequestSha256 != resume.RequestSha256 ||
                    frozen.ContainsKey("--result-format") && frozen["--result-format"] is not ("scalar-mapping-v3" or "scalar-mapping-v4") ||
                    frozen.Keys.Any(k => k is not ("--stage-store" or "--producer-image-sha256" or
                        "--producer-source-snapshot-sha256" or "--source-display-root" or
                        "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                        "--generator-attestation-key-id" or "--generator-request-pins" or "--generator-request-pins-sha256" or
                        "--root-sandbox-request" or "--root-sandbox-request-sha256" or "--result-format")))
                    return Refuse("Incompatible");
                schedule = resume.Schedule.ToArray();
                if (consume is null && Convert.ToHexStringLower(SHA256.HashData(schedule)) != resume.ScheduleSha256)
                    return Refuse("Untrusted");
                frozen.Add("--schedule-sha256", resume.ScheduleSha256);
                frozen.Add("--resume-compatible", resume.SemanticStageSha256 + "," + resume.BirStageSha256);
                frozen.TryAdd("--result-format", "scalar-stage-v2");
                frozen.Add("--stop-after", resume.Stop.ToString().ToLowerInvariant());
                if (resume.Stop == CompilerStep.Rtl) frozen.Add("--clocked-rtl", "CandidateOnly");
                if (consume is not null)
                    _ = ReadSchedule(frozen, approved.RequestSha256, out _, ownedSchedule: schedule);
            }
            if (approved.Project is null || approvedRevision.Retention != approved.Project ||
                approvedRevision.ProjectId != approved.Project.ProjectId ||
                approvedRevision.Schema != "hardwarebridge/project-pin/v1" ||
                frozen.Keys.Any(k => k.StartsWith("--bridge-", StringComparison.Ordinal) ||
                    IsRunPolicyOption(k) ||
                    k.StartsWith("--capture-receipt", StringComparison.Ordinal) ||
                    k is "--snapshot-input" or "--schedule-circt") ||
                !allowScalarMapping && frozen.GetValueOrDefault("--result-format") is ("scalar-mapping-v3" or "scalar-mapping-v4") ||
                (transition is not null
                ? !ScalarResumeInputV1.Pin(transitionPin) || transitionPin == approved.RequestSha256 ||
                  frozen.GetValueOrDefault("--result-format") != "transition-stage-v1" ||
                  frozen.GetValueOrDefault("--stop-after") is not ("hwir" or "rtl")
                : frozen.GetValueOrDefault("--result-format") is not ("scalar-stage-v2" or "elastic-v2" or "scalar-mapping-v3" or "scalar-mapping-v4") ||
                frozen.GetValueOrDefault("--stop-after") is not ("bir" or "architecture" or "schedule" or "hwir" or "rtl") ||
                frozen["--result-format"] is ("scalar-mapping-v3" or "scalar-mapping-v4") && frozen["--stop-after"] is not ("schedule" or "hwir" or "rtl") ||
                frozen["--result-format"] == "elastic-v2" && frozen["--stop-after"] != "rtl" ||
                !frozen.ContainsKey("--stage-store")))
                return Refuse("Incompatible");

            HardwareBridgeStageRetention.VerifyCaptureAssembly(token);
            using var deploymentLease = CoreHlsCaptureEngineV1.AcquireDeploymentLease(deployment, token);
            // HB compares ledger, generation and retention inside the lease commit lock.
            // The approved revision becomes historical as soon as the lease is issued.
            (CoreHlsCaptureRunV1 Run, byte[] RequestBytes, string RequestSha256, string Scalar) issued;
#if BRIDGE_TRANSITION_REUSE_V1
            if (transition is not null)
            {
                var state = engine.ReopenProjectTransition(approvedRevision, approved, currentSelectionSha256,
                    inputs, context, transition, transitionPin!, requireFreshCscEvidence: false, token);
                issued = (state.Run, state.RequestBytes, state.RequestSha256, state.ScalarRequestSha256);
            }
            else
#endif
            {
                var scalar = engine.ReopenProjectRequest(approvedRevision, approved, currentSelectionSha256, inputs,
                    context, requireFreshCscEvidence: false, token);
                issued = (scalar.Run, scalar.RequestBytes, scalar.RequestSha256, scalar.RequestSha256);
            }
            CSharpHlsCompileResponse stageResponse;
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
            bool observedUnconfirmed = false;
#endif
            try
            {
                if (issued.Run.Evidence is not null || issued.Run.FileObservation is not null ||
                    issued.Run.ReferencedNodeObservations.Count != 0 ||
                    issued.Run.CaptureSha256 != approved.Project.CaptureSha256 ||
                    issued.Run.SnapshotSha256 != approved.Project.SnapshotSha256 ||
                    issued.Scalar != approved.RequestSha256 || issued.RequestSha256 != (transitionPin ?? approved.RequestSha256) ||
                    Convert.ToHexStringLower(SHA256.HashData(issued.RequestBytes)) != issued.RequestSha256)
                    return Refuse("Untrusted");

                var retained = new HardwareBridgeStageRetention(engine, approved.Project, issued.Run)
                {
                    ApprovedScalarRequestSha256 = approved.RequestSha256,
                    CheckInputs = inputs.CheckLive,
                    ApprovedTargetFramework = approved.TargetFramework,
                    ApprovedConfiguration = approved.Configuration
                };
                // Long managed work can outlive a workspace lease between stage-store operations.
                // Join renewal before releasing the run, including on cancellation and backend failure.
                using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
                async Task MaintainLeaseAsync()
                {
                    try
                    {
                        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
                        while (await timer.WaitForNextTickAsync(lifetime.Token).ConfigureAwait(false))
                        {
                            retained.CheckInputs?.Invoke();
                            engine.RenewLease(issued.Run, lifetime.Token);
                            retained.CheckInputs?.Invoke();
                        }
                    }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                    catch
                    {
                        lifetime.Cancel();
                        throw;
                    }
                }
                var renewal = MaintainLeaseAsync();
                CSharpHlsCompileResponse result;
                try
                {
                    result = await CompileCoreAsync(new(string.Empty, issued.RequestSha256, workspace, frozen)
                        { OwnedSchedule = schedule }, issued.RequestBytes, retained, lifetime.Token).ConfigureAwait(false);
                }
                finally
                {
                    lifetime.Cancel();
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
                    try { await renewal.ConfigureAwait(false); }
                    finally
                    {
                        // Renewal or cancellation can fail after the ledger has accepted a write.
                        // Keep the original capability for authoritative reconciliation.
                        if (retained.Unconfirmed is { } uncertain) throw uncertain;
                    }
#else
                    await renewal.ConfigureAwait(false);
#endif
                }
                token.ThrowIfCancellationRequested();
                if (result.Outcome is CompilerOutcome.CandidateOnly or CompilerOutcome.BackendFailed)
                {
                    // A returned receipt needs the run lease through the consumer's decision.
                    // This method releases issued.Run in finally, so it cannot safely return
                    // a stage for later delivery when no consumer owns that interval.
                    if (consume is null) return Refuse("AuthorityUnavailable");

                    var identity = new ReopenedProjectIdentity(issued.Run.RunId, approvedRevision, approved);
                    var receipt = FreezeReopenedStage(result, identity, issued.RequestSha256, transitionPin,
                        frozen["--result-format"], frozen["--stop-after"]);
                    // The host limit includes base64 and the complete approved identity.
                    // Reject oversized receipts while the retained run still owns cleanup.
                    var receiptBytes = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(receipt.Encode());
                    retained.CheckInputs?.Invoke();
                    DateTimeOffset expires = engine.RenewLease(issued.Run, token);
                    retained.CheckInputs?.Invoke();
                    if (engine.ReadProjectPin(approved.Project.ProjectId, token).Retention != approved.Project)
                        return Refuse("Stale");
                    token.ThrowIfCancellationRequested();
                    if (DateTimeOffset.UtcNow >= expires)
                        return Refuse("AuthorityUnavailable");
                    DateTimeOffset deadlineUtc = inputs.DeadlineUtc < expires
                        ? inputs.DeadlineUtc : expires;
                    stageResponse = result with
                    {
                        ReopenedProject = identity,
                        ReopenedStage = receipt,
                        ReopenedStageBytes = receiptBytes,
                        ReopenedStageDeadline = deadlineUtc
                    };
                    if (consume is not null)
                    {
                        inputs.CheckLive();
                        TimeSpan remaining = deadlineUtc - DateTimeOffset.UtcNow;
                        if (remaining <= TimeSpan.Zero) return Refuse("AuthorityUnavailable");
                        using var delivery = CancellationTokenSource.CreateLinkedTokenSource(token);
                        delivery.CancelAfter(remaining);
                        // Keep the response buffer private even if a consumer unwraps the
                        // ImmutableArray backing storage. Validate the delivered copy at each gate.
                        var delivered = stageResponse with
                        {
                            ReopenedStageBytes = System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(receiptBytes.AsSpan().ToArray())
                        };
                        var deliveryGate = new object();
                        bool deliveryOpen = true;
                        void Revalidate()
                        {
                            lock (deliveryGate)
                            {
                                if (!deliveryOpen)
                                    throw new InvalidOperationException("Reopened stage delivery has ended.");
                                delivery.Token.ThrowIfCancellationRequested();
                                inputs.CheckLive();
                                engine.VerifyRetainedRunLease(issued.Run, approved.Project, delivery.Token);
                                inputs.CheckLive();
                                if (!delivered.ReopenedStageBytes.AsSpan().SequenceEqual(receiptBytes.AsSpan()))
                                    throw new InvalidDataException("Reopened stage changed during delivery.");
                                if (DateTimeOffset.UtcNow >= deadlineUtc)
                                    throw new OperationCanceledException("Reopened stage delivery expired.");
                                delivery.Token.ThrowIfCancellationRequested();
                            }
                        }
                        try
                        {
                            Revalidate();
                            bool accepted = await consume(delivered, deadlineUtc, Revalidate, delivery.Token).ConfigureAwait(false);
                            Revalidate();
                            if (!accepted) return Refuse("ConsumerRejected");
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested &&
                            (delivery.IsCancellationRequested || DateTimeOffset.UtcNow >= deadlineUtc))
                        {
                            return Refuse("AuthorityUnavailable");
                        }
                        finally
                        {
                            lock (deliveryGate) deliveryOpen = false;
                        }
                    }
                }
                else stageResponse = result;
            }
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
            catch (CoreHlsAdvanceUncertainException uncertain)
            {
                // Release may advance the same authority and hide the original head.
                CSharpHlsCompileResponse response = ObserveUnconfirmedAdvance(uncertain);
                observedUnconfirmed = true;
                return response;
            }
#endif
            finally
            {
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
                try { engine.Release(issued.Run); }
                catch (Exception error) when (observedUnconfirmed && error is
                    (IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or
                        OperationCanceledException or CryptographicException))
                {
                    // Cleanup was attempted. Preserve the earlier authoritative observation.
                }
#else
                engine.Release(issued.Run);
#endif
            }
            if (stageResponse.ReopenedStageDeadline is { } deadline)
            {
                token.ThrowIfCancellationRequested();
                if (DateTimeOffset.UtcNow >= deadline) return Refuse("AuthorityUnavailable");
                inputs.CheckLive();
                if (DateTimeOffset.UtcNow >= deadline) return Refuse("AuthorityUnavailable");
            }
            return stageResponse;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
        }
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
        catch (CoreHlsAdvanceUncertainException uncertain)
        {
            return ObserveUnconfirmedAdvance(uncertain);
        }
#endif
        catch (CoreHlsPinConflictException conflict)
        {
            // Only the owner may approve a new revision. Preserve the strict Studio v1 envelope.
            return Refuse("Stale") with { ConflictingProjectPin = conflict.Current };
        }
        catch (CoreHlsReuseException ex) { return Refuse(ex.Reason.ToString()); }
        catch (InvalidDataException) { return Refuse("Untrusted"); }
        catch (NotSupportedException) { return Refuse("Incompatible"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { return Refuse("AuthorityUnavailable"); }
        catch (Exception ex) when (ex is ArgumentException or JsonException or CryptographicException)
        { return Refuse("Untrusted"); }
#if BRIDGE_PROTECTED_DEPLOYMENT_V1

        CSharpHlsCompileResponse ObserveUnconfirmedAdvance(CoreHlsAdvanceUncertainException uncertain)
        {
            CoreHlsProjectPinV1? current = null;
            // The caller can cancel execution, but an observed loss of commit acknowledgement
            // still requires one bounded read through the same authority.
            using var reconciliation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { current = engine.ReconcileProjectPin(approvedRevision.ProjectId, uncertain, reconciliation.Token); }
            catch (CoreHlsPinConflictException conflict)
            {
                if (conflict.Current.ProjectId == approvedRevision.ProjectId) current = conflict.Current;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or OperationCanceledException or CryptographicException) { }
            // Older approved SDKs do not attach the pre-Advance head. The
            // admission revision is not a substitute for the authority CAS base.
            long? previousGeneration = null;
            string? previousLedger = null;
            if (uncertain.Data["CircuitWeave.HardwareBridge.PreviousAuthorityGeneration"] is long generation &&
                generation > 0 && generation == uncertain.ProposedGeneration - 1 &&
                uncertain.Data["CircuitWeave.HardwareBridge.PreviousAuthorityLedgerSha256"] is string ledger &&
                ScalarResumeInputV1.Pin(ledger))
            {
                previousGeneration = generation;
                previousLedger = ledger;
            }
            return Refuse("AuthorityUnavailable") with
            {
                UnconfirmedAdvance = new(uncertain.ProposedGeneration, uncertain.ProposedLedgerSha256, current,
                    current is not null && current.ProjectId == approvedRevision.ProjectId &&
                    current.Generation == uncertain.ProposedGeneration &&
                    current.LedgerSha256 == uncertain.ProposedLedgerSha256 && current.Retention == approved.Project)
                { PreviousGeneration = previousGeneration, PreviousLedgerSha256 = previousLedger }
            };
        }
#endif
    }

    private static ReopenedStageReceiptV1 FreezeReopenedStage(CSharpHlsCompileResponse response,
        ReopenedProjectIdentity identity, string request, string? transition, string format, string stop)
    {
        if (response.Publication != PublicationOutcome.NotRun || response.Payload is not { Length: > 0 } payload ||
            Encoding.UTF8.GetByteCount(payload) > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("Expected a bounded unpublished stage.");
        bool failed = response.Outcome == CompilerOutcome.BackendFailed;
        var (invocation, snapshot, hwir, rtl) = (response.StageResult, response.TransitionStage, response.ElasticResult) switch
        {
            ({ } s, null, null) when (format is "scalar-stage-v2" or "scalar-mapping-v3" or "scalar-mapping-v4" || format == "elastic-v2" && failed) &&
                transition is null && s.RequestSha256 == request && s.Outcome == response.Outcome &&
                s.RequestedStage.ToString().ToLowerInvariant() == stop && s.PartialHwir == failed =>
                (s.Invocation, s.SnapshotSha256, s.HwirSha256, s.RtlSha256),
            (null, { } t, null) when format == "transition-stage-v1" && transition == request &&
                t.RequestSha256 == request && t.Outcome == response.Outcome && t.ManifestSha256 is null &&
                (t.Profile.PartialHwir is not null) == failed =>
                (t.Invocation, t.SnapshotSha256, t.HwirSha256, t.Profile.Candidate?.RtlSha256),
            (null, null, { Candidate: var e }) when format == "elastic-v2" && !failed &&
                transition is null && e.RequestSha256 == request && stop == "rtl" =>
                (e.Invocation, e.SnapshotSha256, e.CoreHwirSha256, e.CoreRtlSha256),
            _ => throw new InvalidDataException("Reopened stage differs from its approved route.")
        };
        if (invocation == Guid.Empty || !Digest(snapshot) || failed && stop != "rtl" ||
            (stop is "hwir" or "rtl") != (hwir is not null) || hwir is not null && !Digest(hwir) ||
            (stop == "rtl" && !failed) != (rtl is not null) || rtl is not null && !Digest(rtl))
            throw new InvalidDataException("Inconsistent reopened artifact lineage.");
        var bytes = Encoding.UTF8.GetBytes(payload);
        var composition = format is "scalar-mapping-v3" or "scalar-mapping-v4"
            ? ReadReopenedMapping(payload, request, snapshot, response.StageResult?.PhysicalBindings, format)
            : response.StageResult?.PhysicalBindings?.EncodeComposition();
        return new ReopenedStageReceiptV1(identity.RunId, identity.ApprovedRevision, identity.Inputs, request, transition,
            format, stop, invocation, snapshot, response.Outcome.ToString(), hwir, rtl, failed,
            Sha(bytes), Convert.ToBase64String(bytes))
        {
            CompositionSha256 = composition is null ? null : Sha(composition),
            CompositionBytes = composition?.Length,
            CompositionBase64 = composition is { Length: <= 96 * 1024 } ? Convert.ToBase64String(composition) : null
        };
    }

    private static byte[]? ReadReopenedMapping(string payload, string request, string snapshot,
        FixedBindingReport? bindings, string format)
    {
        using var document = JsonDocument.Parse(payload);
        var envelope = document.RootElement;
        if (envelope.GetProperty("schema").GetString() != ScalarStageSchema)
            throw new InvalidDataException("Unexpected scalar stage schema.");
        var result = envelope.GetProperty("result");
        if (Sha(Encoding.UTF8.GetBytes(result.GetRawText())) != envelope.GetProperty("resultSha256").GetString() ||
            result.GetProperty("requestSha256").GetString() != request ||
            result.GetProperty("snapshotSha256").GetString() != snapshot)
            throw new InvalidDataException("Scalar stage identity differs from its envelope.");
        var encoded = result.GetProperty("bindingsBase64");
        if (bindings is null)
        {
            if (encoded.ValueKind != JsonValueKind.Null || result.GetProperty("bindingsSha256").ValueKind != JsonValueKind.Null ||
                result.GetProperty("bindingsBytes").ValueKind != JsonValueKind.Null)
                throw new InvalidDataException("Unexpected scalar mapping evidence.");
            return null;
        }
        if (encoded.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("Missing inline scalar mapping.");
        var bytes = encoded.GetBytesFromBase64();
        if (bytes.Length is < 1 or > 96 * 1024 || result.GetProperty("bindingsBytes").GetInt32() != bytes.Length ||
            Sha(bytes) != result.GetProperty("bindingsSha256").GetString())
            throw new InvalidDataException("Scalar mapping differs from the stage pin.");
        var bir = result.GetProperty("birId").GetString() ?? throw new InvalidDataException("Missing scalar BIR identity.");
        var expected = format == "scalar-mapping-v4"
            ? bindings.EncodeCompositionV4(request, snapshot, bir)
            : bindings.EncodeCompositionV3(request, snapshot, bir);
        if (!bytes.AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("Scalar mapping differs from the admitted bindings.");
        return bytes;
    }
}
#endif
