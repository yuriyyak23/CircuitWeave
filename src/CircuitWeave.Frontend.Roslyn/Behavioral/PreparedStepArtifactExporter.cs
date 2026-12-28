using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    // Candidate bytes only: admission independently verifies source and effect identities.
    private static (byte[] Bir, byte[] EffectMap) ExportPreparedStepArtifacts(
        IdentityBoundStepMemoryContext context, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(context);
        token.ThrowIfCancellationRequested();
        byte[] bir = MemoryBoundaryCheckpointCodec.Encode(context.Boundary, token);
        string sha = Convert.ToHexStringLower(SHA256.HashData(bir));
        var projection = context.Projection;
        if (projection.Effects.IsDefault || projection.Effects.Length != 4)
            throw new InvalidDataException("Prepared effect map requires four effects.");
        // Bound each wire string before JSON serialization; the final reader enforces
        // the exact escaped wire size and escape grammar.
        static void CheckString(string? value)
        {
            if (value is null || value.Length > 4096)
                throw new InvalidDataException("Prepared effect map string exceeds the wire limit.");
            try
            {
                if (new UTF8Encoding(false, true).GetByteCount(value) > 4096)
                    throw new InvalidDataException("Prepared effect map string exceeds the wire limit.");
            }
            catch (EncoderFallbackException e)
            {
                throw new InvalidDataException("Prepared effect map string is not valid UTF-8.", e);
            }
        }
        CheckString(projection.ImageSha256);
        CheckString(projection.SourceRegionId);
        CheckString(projection.BackingRegionId);
        foreach (var effect in projection.Effects)
        {
            token.ThrowIfCancellationRequested();
            if (effect is null) throw new InvalidDataException("Prepared effect is missing.");
            CheckString(effect.OperationId); CheckString(effect.SourceEffectId); CheckString(effect.BlockId);
            CheckString(effect.IndexValueId); CheckString(effect.DataValueId); CheckString(effect.InputVersion);
            if (effect.OutputVersion is not null) CheckString(effect.OutputVersion);
            CheckString(effect.SourcePath); CheckString(effect.SourceSha256);
        }
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "circuitweave.step-schedule-effect-map/v1-draft");
            writer.WriteString("boundarySha256", sha);
            writer.WriteString("imageSha256", projection.ImageSha256);
            writer.WriteString("sourceRegionId", projection.SourceRegionId);
            writer.WriteString("backingRegionId", projection.BackingRegionId);
            writer.WriteStartArray("effects");
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                var e = projection.Effects[i];
                writer.WriteStartObject();
                writer.WriteNumber("ordinal", i);
                writer.WriteString("alias", e.OperationId);
                writer.WriteString("sourceEffectId", e.SourceEffectId);
                writer.WriteString("blockId", e.BlockId);
                writer.WriteNumber("effectOrder", e.EffectOrder);
                writer.WriteString("indexValueId", e.IndexValueId);
                writer.WriteString("dataValueId", e.DataValueId);
                writer.WriteString("inputVersion", e.InputVersion);
                if (e.OutputVersion is null) writer.WriteNull("outputVersion"); else writer.WriteString("outputVersion", e.OutputVersion);
                writer.WriteString("sourcePath", e.SourcePath);
                writer.WriteNumber("sourceStart", e.SourceStart);
                writer.WriteNumber("sourceLength", e.SourceLength);
                writer.WriteString("sourceSha256", e.SourceSha256);
                writer.WriteEndObject();
            }
            writer.WriteEndArray(); writer.WriteEndObject(); writer.Flush();
        }
        token.ThrowIfCancellationRequested();
        byte[] map = stream.ToArray();
        if (!StepEffectMapDraftJoin.Matches(map, projection, sha, token))
            throw new InvalidDataException("Prepared effect map is outside the supported wire contract.");
        return (bir, map);
    }
}
