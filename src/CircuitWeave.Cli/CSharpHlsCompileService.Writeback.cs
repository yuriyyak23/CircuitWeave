using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private static CSharpHlsCompileResponse WritebackStageResponse(RamWritebackCandidate written,
        CompilerStep stop, string image, string source, bool birBound, string? selection, bool fullBir, bool headerFusion, bool mapping,
        string? expectedMappingSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ClockedCompilationOutcome result = written.Result;
        if (headerFusion && result is not ({ Outcome: CompilerOutcome.CandidateOnly, Candidate: not null } or
            { Outcome: CompilerOutcome.BackendFailed, PartialHwir: not null }))
        {
            string message = result.Diagnostics.IsDefaultOrEmpty
                ? "Folded-header lowering did not produce validated HWIR."
                : result.Diagnostics[0].Message;
            throw new InvalidDataException(message);
        }
        ClockedCandidate? candidate = result.Candidate ?? result.PartialHwir;
        byte[]? hwir = candidate?.CopyHwir();
        byte[]? rtl = result.Candidate?.CopyRtl();
        if (written.Certificate is null || written.CertificateSha256 is null ||
            result.Outcome == CompilerOutcome.CandidateOnly &&
                (hwir is null || (stop == CompilerStep.Rtl) != (rtl is not null)))
            throw new InvalidDataException("Certified writeback differs from the requested stage.");
        if (result.Outcome == CompilerOutcome.CandidateOnly && stop == CompilerStep.Rtl && expectedMappingSha256 is not null &&
            (written.FoldedRtlReplayIdentity is not { } identity || identity.Invocation != written.Invocation ||
                identity.RequestSha256 != written.RequestSha256 || identity.SnapshotSha256 != written.SnapshotSha256 ||
                identity.Selection != selection || identity.BirSha256 != written.Plan.BirSha256 ||
                identity.ParentArchitectureSha256 != written.Plan.ParentArchitectureSha256 ||
                identity.ParentCheckpointSha256 != written.Plan.ParentCheckpointSha256 ||
                identity.ParentHwirSha256 != written.Plan.ParentHwirSha256 || identity.PlanSha256 != written.PlanSha256 ||
                identity.CertificateSha256 != written.CertificateSha256 ||
                identity.MappingSha256 != expectedMappingSha256 || identity.MappingSha256 != written.MemoryMappingSha256 ||
                identity.LoweredHwirSha256 != candidate?.HwirSha256 || identity.RtlSha256 != candidate?.RtlSha256))
            throw new InvalidDataException("Folded RTL replay differs from the identity issued by Core.");
        if ((long)(hwir?.Length ?? 0) + (rtl?.Length ?? 0) > 5 * 1024 * 1024)
            throw new InvalidDataException("Certified writeback exceeds the stage result budget.");
        string version = (fullBir, mapping, headerFusion, selection) switch
        {
            (true, true, _, "dedicated") => "v7",
            (true, true, _, _) => "v9",
            (true, false, true, "dedicated") => "v6",
            (true, false, true, _) => "v8",
            (true, false, false, "dedicated") => "v5",
            (true, false, false, _) => "v4",
            (_, _, _, not null) => "v3",
            _ => birBound ? "v2" : "v1"
        };
        var payload = new
        {
            schema = "circuitweave.ram-writeback-stage-result/" + version,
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
            if (mapping)
            {
                if (written.MemoryMapping is not { } mappingBytes || written.MemoryMappingSha256 is null)
                    throw new InvalidDataException("Missing certified memory mapping.");
                string digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(mappingBytes));
                if (digest != written.MemoryMappingSha256)
                    throw new InvalidDataException("Memory mapping differs from its pin.");
                using JsonDocument document = JsonDocument.Parse(json);
                using MemoryStream buffer = new MemoryStream();
                using Utf8JsonWriter writer = new Utf8JsonWriter(buffer);
                writer.WriteStartObject();
                foreach (JsonProperty property in document.RootElement.EnumerateObject()) property.WriteTo(writer);
                writer.WriteString("selection", selection);
                writer.WritePropertyName("memoryMapping");
                writer.WriteRawValue(mappingBytes);
                writer.WriteString("memoryMappingSha256", digest);
                writer.WriteEndObject();
                writer.Flush();
                json = System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
            }
            else
            {
                JsonObject selectedPayload = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
                selectedPayload["selection"] = selection;
                json = selectedPayload.ToJsonString(JsonSerializerOptions.Web);
            }
            if (System.Text.Encoding.UTF8.GetByteCount(json) >
                8 * 1024 * 1024 - System.Text.Encoding.UTF8.GetByteCount(Environment.NewLine))
                throw new InvalidDataException("Writeback exceeds the stage result envelope.");
        }
        token.ThrowIfCancellationRequested();
        return new(result.Outcome, json, result.Outcome != CompilerOutcome.CandidateOnly);
    }
}
