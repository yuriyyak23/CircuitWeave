using System.Text.Json;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private static CSharpHlsCompileResponse WritebackStageResponse(RamWritebackCandidate written,
        CompilerStep stop, string image, string source, bool birBound, string? selection, bool fullBir)
    {
        var result = written.Result;
        var candidate = result.Candidate ?? result.PartialHwir;
        byte[]? hwir = candidate?.CopyHwir();
        byte[]? rtl = result.Candidate?.CopyRtl();
        if (written.Certificate is null || written.CertificateSha256 is null ||
            result.Outcome == CompilerOutcome.CandidateOnly &&
                (hwir is null || (stop == CompilerStep.Rtl) != (rtl is not null)))
            throw new InvalidDataException("Certified writeback differs from the requested stage.");
        if ((long)(hwir?.Length ?? 0) + (rtl?.Length ?? 0) > 5 * 1024 * 1024)
            throw new InvalidDataException("Certified writeback exceeds the stage result budget.");
        var payload = new
        {
            schema = fullBir
                ? (selection == "dedicated" ? "circuitweave.ram-writeback-stage-result/v5" : "circuitweave.ram-writeback-stage-result/v4") :
                selection is not null ? "circuitweave.ram-writeback-stage-result/v3" :
                birBound ? "circuitweave.ram-writeback-stage-result/v2" : "circuitweave.ram-writeback-stage-result/v1",
            status = result.Outcome.ToString(),
            stage = result.Outcome == CompilerOutcome.BackendFailed ? "Hwir" : stop.ToString(),
            written.Invocation,
            written.RequestSha256,
            written.SnapshotSha256,
            producerImageSha256 = image,
            producerSourceSnapshotSha256 = source,
            written.Plan,
            written.PlanSha256,
            written.Certificate,
            written.CertificateSha256,
            hwirSha256 = candidate?.HwirSha256,
            hwir,
            rtlSha256 = result.Candidate?.RtlSha256,
            rtl,
            partialHwir = result.PartialHwir is not null,
            result.Diagnostics,
            written.Publication,
            written.Verification
        };
        string json = JsonSerializer.Serialize(payload, JsonSerializerOptions.Web);
        if (selection is not null)
        {
            var selectedPayload = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            selectedPayload["selection"] = selection;
            json = selectedPayload.ToJsonString(JsonSerializerOptions.Web);
            if (System.Text.Encoding.UTF8.GetByteCount(json) >
                8 * 1024 * 1024 - System.Text.Encoding.UTF8.GetByteCount(Environment.NewLine))
                throw new InvalidDataException("Writeback exceeds the stage result envelope.");
        }
        return new(result.Outcome, json, result.Outcome != CompilerOutcome.CandidateOnly);
    }
}
