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

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Borrow the host's verified engine and current input lease. The caller
    /// keeps both alive and protects the runtime and input directories through completion.
    /// Only HB issues, renews and releases the temporary run. No fresh Csc observation
    /// or publication authority is transferred by reopening a retained project.</summary>
    public static async Task<CSharpHlsCompileResponse> CompileReopenedAsync(
        CoreHlsCaptureEngineV1 engine, CoreHlsDeploymentPinsV1 deployment,
        CoreHlsProjectPinV1 approvedRevision, CoreHlsProjectReusePinsV1 approved,
        string currentSelectionSha256, CoreHlsCaptureEngineV1.InputLease inputs,
        CoreHlsRequestInputV2 context, string workspace, IReadOnlyDictionary<string, string> options,
        CancellationToken token = default)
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
            if (approved.Project is null || approvedRevision.Retention != approved.Project ||
                approvedRevision.ProjectId != approved.Project.ProjectId ||
                approvedRevision.Schema != "hardwarebridge/project-pin/v1" ||
                frozen.Keys.Any(k => k.StartsWith("--bridge-", StringComparison.Ordinal) ||
                    k.StartsWith("--run-policy-", StringComparison.Ordinal) ||
                    k.StartsWith("--capture-receipt", StringComparison.Ordinal) ||
                    k is "--snapshot-input" or "--validation-mode" or "--schedule-circt") ||
                frozen.GetValueOrDefault("--result-format") is not ("scalar-stage-v2" or "elastic-v2") ||
                frozen.GetValueOrDefault("--stop-after") is not ("bir" or "architecture" or "schedule" or "hwir" or "rtl") ||
                frozen["--result-format"] == "elastic-v2" && frozen["--stop-after"] != "rtl" ||
                !frozen.ContainsKey("--stage-store"))
                return Refuse("Incompatible");

            HardwareBridgeStageRetention.VerifyCaptureAssembly(token);
            using var deploymentLease = CoreHlsCaptureEngineV1.AcquireDeploymentLease(deployment, token);
            // HB compares ledger, generation and retention inside the lease commit lock.
            // The approved revision becomes historical as soon as the lease is issued.
            var issued = engine.ReopenProjectRequest(approvedRevision, approved, currentSelectionSha256, inputs, context,
                requireFreshCscEvidence: false, token);
            try
            {
                if (issued.Run.Evidence is not null || issued.Run.FileObservation is not null ||
                    issued.Run.ReferencedNodeObservations.Count != 0 ||
                    issued.Run.CaptureSha256 != approved.Project.CaptureSha256 ||
                    issued.Run.SnapshotSha256 != approved.Project.SnapshotSha256 ||
                    issued.RequestSha256 != approved.RequestSha256 ||
                    Convert.ToHexStringLower(SHA256.HashData(issued.RequestBytes)) != approved.RequestSha256)
                    return Refuse("Untrusted");

                var retained = new HardwareBridgeStageRetention(engine, approved.Project, issued.Run);
                var result = await CompileCoreAsync(new(string.Empty, approved.RequestSha256, workspace, frozen),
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
