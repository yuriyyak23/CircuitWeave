using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    internal static async Task<string> ClockedResultAsync(
        CompilationResult<ClockedCompilationOutcome> transitionResult, ClockedCandidate candidate,
        CSharpHlsRequestV2 request, string requestSha256, string snapshotSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, string workspace,
        IReadOnlyDictionary<string, string> optional, bool clockedExport, bool clockedAuditedExport,
        Action<System.Text.Json.Nodes.JsonObject>? bindContext, CancellationToken token)
    {
        var design = candidate.OpenDesign();
        var mlir = new CirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()), token);
        if (clockedExport)
        {
            if (optional["--expected-hwir-sha256"].ToLowerInvariant() != candidate.HwirSha256 ||
                optional["--expected-mlir-sha256"].ToLowerInvariant() != mlir.ContentDigest)
                throw new InvalidDataException("Clocked export requires the previously inspected HWIR and MLIR pins.");
            if (!OperatingSystem.IsLinux() ||
                request.Toolchain.CirctExecutablePath is not { } executable ||
                executable != optional["--clocked-firtool"] ||
                request.Toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256)
                throw new InvalidDataException("Clocked export requires the same qualified firtool path and SHA in the pinned request.");
            var bridge = new PinnedProcessToolBridge([new PinnedTool("firtool", executable,
                CirctScalarCandidateEmitter.QualifiedExecutableSha256)]);
            // Give each export an exclusive directory even for simultaneous identical requests.
            string work = Path.Combine(Path.GetFullPath(workspace), "cw-clocked-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            CirctScalarCandidateArtifacts export;
            try
            {
                export = await new CirctScalarCandidateEmitter(bridge)
                    .EmitClockedCandidateAsync(design, work, candidate.HwirSha256, mlir.ContentDigest, token)
                    .ConfigureAwait(false);
            }
            finally
            {
                Directory.Delete(work, recursive: false);
            }
            token.ThrowIfCancellationRequested();
            if (export.CanonicalHwirSha256 != design.CanonicalDigest ||
                export.MlirSha256 != mlir.ContentDigest || export.MlirText != mlir.Text ||
                export.VersionToolAudit is null || export.ExportToolAudit is null)
                throw new InvalidDataException("Unbound clocked CIRCT export.");
            var exportPayload = new
            {
                schema = clockedAuditedExport ? "circuitweave.clocked-circt-sv-result/v2" :
                    "circuitweave.clocked-circt-sv-result/v1",
                status = "CandidateOnly",
                transitionResult.Invocation, transitionResult.RequestSha256, transitionResult.SnapshotSha256,
                producerImageSha256, producerSourceSnapshotSha256,
                candidate.HwirSha256, hwirBytes = candidate.CopyHwir(), design.CanonicalDigest,
                inputRequestSha256 = requestSha256, inputSnapshotSha256 = snapshotSha256,
                export.ModuleName, export.MlirText, export.MlirSha256,
                nativeRtlBytes = candidate.CopyRtl(), candidate.RtlSha256,
                circtRtlBytes = System.Text.Encoding.UTF8.GetBytes(export.SystemVerilogText),
                export.SystemVerilogSha256, export.CirctExecutableSha256,
                release = CirctScalarCandidateEmitter.QualifiedRelease,
                export.VersionToolAudit, export.ExportToolAudit,
                publication = "NotRun", verification = "NotRun"
            };
            string result;
            if (clockedAuditedExport)
            {
                var document = JsonSerializer.SerializeToNode(exportPayload, JsonSerializerOptions.Web)!.AsObject();
                document["firtoolPath"] = executable;
                document["firtoolWorkingDirectory"] = work;
                document["firtoolVersionStdout"] = export.FirtoolVersionStdout;
                bindContext?.Invoke(document);
                result = document.ToJsonString(JsonSerializerOptions.Web);
                if (Encoding.UTF8.GetByteCount(result) > 8 * 1024 * 1024)
                    throw new InvalidDataException("Clocked export exceeds the parity reader limit.");
                using var encoded = JsonDocument.Parse(result);
                _ = ClockedParityExport.Open(encoded.RootElement);
                token.ThrowIfCancellationRequested();
            }
            else
                result = JsonSerializer.Serialize(exportPayload, JsonSerializerOptions.Web);
            return result;
        }
        string inspection = JsonSerializer.Serialize(new
        {
            schema = "circuitweave.clocked-mlir-result/v1", status = "CandidateOnly",
            transitionResult.Invocation, transitionResult.RequestSha256, transitionResult.SnapshotSha256,
            transitionResult.HwirSha256, hwirBytes = candidate.CopyHwir(),
            mlir.Text, mlir.ContentDigest, nativeRtlBytes = candidate.CopyRtl(), candidate.RtlSha256,
            verification = "NotRun", publication = "NotRun"
        }, JsonSerializerOptions.Web);
        if (bindContext is not null)
        {
            var document = System.Text.Json.Nodes.JsonNode.Parse(inspection)!.AsObject();
            bindContext(document);
            inspection = document.ToJsonString(JsonSerializerOptions.Web);
        }
        return inspection;
    }
}
