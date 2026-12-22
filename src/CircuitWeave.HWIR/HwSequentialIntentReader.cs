using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Reads an independently pinned sequential intent and checks its declarations against the candidate HWIR.</summary>
public static class HwSequentialIntentReader
{
    private const int MaximumBytes = 256 * 1024;
    private const int MaximumRows = 512;
    private const int MaximumDepth = 8;

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = MaximumDepth,
        Converters =
        {
            new JsonStringEnumConverter<HwClockEdge>(allowIntegerValues: false),
            new JsonStringEnumConverter<HwResetKind>(allowIntegerValues: false),
            new JsonStringEnumConverter<HwResetPolarity>(allowIntegerValues: false)
        }
    };

    /// <summary>Verifies exact source bytes before decoding. A successful declaration carries no behavior verdict.</summary>
    public static HwSequentialIntentV1 ReadPinned(ReadOnlySpan<byte> source, string expectedSha256,
        HwDesign design, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (source.Length is < 1 or > MaximumBytes ||
            expectedSha256 is not { Length: 64 } || !expectedSha256.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException("Invalid sequential intent size or pin.");

        byte[] owned = source.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expectedSha256)
            throw new InvalidDataException("Sequential intent does not match the independent pin.");

        try
        {
            using JsonDocument document = JsonDocument.Parse(owned,
                new JsonDocumentOptions { MaxDepth = MaximumDepth, AllowDuplicateProperties = false });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("cpu", out _) ||
                !BoundedRows(root, "memories") || !BoundedRows(root, "channels") || !BoundedRows(root, "clocks"))
                throw new InvalidDataException("Sequential intent has missing or unbounded declarations.");

            foreach (JsonElement clock in root.GetProperty("clocks").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (clock.GetProperty("edge").GetString() is not ("Rising" or "Falling"))
                    throw new InvalidDataException("Unknown sequential intent clock edge.");

                JsonElement reset = clock.GetProperty("reset");
                if (reset.ValueKind != JsonValueKind.Null &&
                    (reset.GetProperty("kind").GetString() is not ("Synchronous" or "Asynchronous") ||
                     reset.GetProperty("polarity").GetString() is not ("ActiveHigh" or "ActiveLow")))
                    throw new InvalidDataException("Unknown sequential intent reset kind or polarity.");
            }

            foreach (string section in new[] { "clocks", "memories", "channels" })
            {
                foreach (JsonElement row in root.GetProperty(section).EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    foreach (JsonProperty field in row.EnumerateObject())
                    {
                        if (field.Value.ValueKind == JsonValueKind.String &&
                            Encoding.UTF8.GetByteCount(field.Value.GetString()!) is < 1 or > 1024)
                            throw new InvalidDataException("Sequential intent identifier exceeds its byte bound.");
                        if (field.NameEquals("reset") && field.Value.ValueKind == JsonValueKind.Object &&
                            field.Value.GetProperty("signal").GetString() is { } signal &&
                            Encoding.UTF8.GetByteCount(signal) is < 1 or > 1024)
                            throw new InvalidDataException("Sequential intent reset identifier exceeds its byte bound.");
                    }
                }
            }

            var intent = root.Deserialize<HwSequentialIntentV1>(Wire)
                ?? throw new InvalidDataException("Missing sequential intent.");
            if (new HwSequentialIntentPreflight().Inspect(design, intent, token).Status == HwSequentialIntentStatus.Refused)
                throw new InvalidDataException("Sequential intent differs from the candidate HWIR.");

            token.ThrowIfCancellationRequested();
            return intent;
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("Malformed sequential intent.", error);
        }
    }

    private static bool BoundedRows(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement rows) && rows.ValueKind == JsonValueKind.Array &&
        rows.GetArrayLength() <= MaximumRows;
}
