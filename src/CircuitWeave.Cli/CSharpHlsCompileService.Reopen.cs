#if BRIDGE_PROJECT_PIN_V1
using System.Security.Cryptography;
using System.Text.Json;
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

/// <summary>Exact scalar resume selection. The deployment supplies the HB authority,
/// producer pins and private stage directory separately.</summary>
public sealed record ScalarResumeInputV1(string RequestSha256, string SemanticStageSha256,
    string BirStageSha256, CompilerStep Stop, ReadOnlyMemory<byte> Schedule, string ScheduleSha256);

public sealed partial class CSharpHlsCompileService
{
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
        CoreHlsTransitionV1? transition, string? transitionPin, CancellationToken token, ScalarResumeInputV1? resume = null)
    {
        static CSharpHlsCompileResponse Refuse(string reason) => new(CompilerOutcome.Refused,
            JsonSerializer.Serialize(new
            {
                schema = "circuitweave.project-reuse-refusal/v1", status = "Refused",
                code = "CWHLS3001", reasonCode = reason, hasFreshCscEvidence = false,
                publication = "NotRun", verification = "NotRun"
            }), true);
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
                static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
                if (!Pin(resume.RequestSha256) || approved.RequestSha256 != resume.RequestSha256 ||
                    !Pin(resume.SemanticStageSha256) || !Pin(resume.BirStageSha256) ||
                    resume.SemanticStageSha256 == resume.BirStageSha256 || !Pin(resume.ScheduleSha256) ||
                    resume.Schedule.Length is < 1 or > 1024 * 1024 ||
                    resume.Stop is not (CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl) ||
                    frozen.Keys.Any(k => k is not ("--stage-store" or "--producer-image-sha256" or
                        "--producer-source-snapshot-sha256" or "--source-display-root" or
                        "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                        "--generator-attestation-key-id" or "--generator-request-pins" or "--generator-request-pins-sha256" or
                        "--root-sandbox-request" or "--root-sandbox-request-sha256")))
                    return Refuse("Incompatible");
                schedule = resume.Schedule.ToArray();
                if (Convert.ToHexStringLower(SHA256.HashData(schedule)) != resume.ScheduleSha256)
                    return Refuse("Untrusted");
                frozen.Add("--schedule-sha256", resume.ScheduleSha256);
                frozen.Add("--resume-compatible", resume.SemanticStageSha256 + "," + resume.BirStageSha256);
                frozen.Add("--result-format", "scalar-stage-v2");
                frozen.Add("--stop-after", resume.Stop.ToString().ToLowerInvariant());
                if (resume.Stop == CompilerStep.Rtl) frozen.Add("--clocked-rtl", "CandidateOnly");
            }
            if (approved.Project is null || approvedRevision.Retention != approved.Project ||
                approvedRevision.ProjectId != approved.Project.ProjectId ||
                approvedRevision.Schema != "hardwarebridge/project-pin/v1" ||
                frozen.Keys.Any(k => k.StartsWith("--bridge-", StringComparison.Ordinal) ||
                    k.StartsWith("--run-policy-", StringComparison.Ordinal) ||
                    k.StartsWith("--capture-receipt", StringComparison.Ordinal) ||
                    k is "--snapshot-input" or "--validation-mode" or "--schedule-circt") ||
                (transition is not null
                ? !Digest(transitionPin) || frozen.GetValueOrDefault("--result-format") != "transition-stage-v1" ||
                  frozen.GetValueOrDefault("--stop-after") is not ("hwir" or "rtl")
                : frozen.GetValueOrDefault("--result-format") is not ("scalar-stage-v2" or "elastic-v2") ||
                frozen.GetValueOrDefault("--stop-after") is not ("bir" or "architecture" or "schedule" or "hwir" or "rtl") ||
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
                    ApprovedScalarRequestSha256 = approved.RequestSha256
                };
                var result = await CompileCoreAsync(new(string.Empty, issued.RequestSha256, workspace, frozen)
                    { OwnedSchedule = schedule },
                    issued.RequestBytes, retained, token).ConfigureAwait(false);
                if (result.Outcome is CompilerOutcome.CandidateOnly or CompilerOutcome.BackendFailed)
                {
                    engine.RenewLease(issued.Run, token);
                    if (engine.ReadProjectPin(approved.Project.ProjectId, token).Retention != approved.Project)
                        return Refuse("Stale");
                    return result with { ReopenedProject = new(issued.Run.RunId, approvedRevision, approved) };
                }
                return result;
            }
            finally { engine.Release(issued.Run); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
        }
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
    }
}
#endif
