using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Canonical candidate exchange only. The caller retains responsibility for custody.</summary>
public static class NopReaderReadyExportCodecV1
{
    // CWFG-C1-F00-WIRE, cw.nop-reader-ready/v1. Byte arrays use JSON base64.
    private const int ArtifactLimit = 16 * 1024 * 1024;
    private const int EnvelopeLimit = 96 * 1024 * 1024;
    private sealed record SourcePin(string Path, byte[] Bytes, string Sha256);
    private sealed record Wire(string SchemaVersion, Guid AttemptId, string OwnerId, string CustodyId,
        SourcePin[] SourcePins, byte[] CanonicalBytes, string CanonicalSha256,
        bool CanScheduleSta, bool CanMaterializeHwir, string? RefusalCode, string? RefusalReason);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 16
    };

    private static bool ValidText(string? value) =>
        value is { Length: <= 4096 } && !string.IsNullOrWhiteSpace(value) && !value.Contains('\0');

    private static bool ValidPath(string path) =>
        ValidText(path) && !path.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static bool Matches(byte[] bytes, string digest) =>
        bytes is { Length: > 0 and <= ArtifactLimit } &&
        Convert.ToHexStringLower(SHA256.HashData(bytes)) == digest;

    // Bound the collection before the serializer allocates an array or decodes its contents.
    private static Wire ReadWire(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > EnvelopeLimit) throw new JsonException("Invalid envelope size.");
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 16 });
        int pins = 0;
        bool inPins = false;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.String && reader.ValueSpan.Length > 4 * ((ArtifactLimit + 2) / 3))
                throw new JsonException("Encoded value exceeds the artifact limit.");
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                if (reader.CurrentDepth != 1) throw new JsonException("Unexpected array.");
                inPins = true;
            }
            else if (reader.TokenType == JsonTokenType.EndArray) inPins = false;
            else if (inPins && reader.CurrentDepth == 2 && reader.TokenType != JsonTokenType.EndObject &&
                (reader.TokenType != JsonTokenType.StartObject || ++pins > 3))
                throw new JsonException("Expected up to three source objects.");
        }
        return JsonSerializer.Deserialize<Wire>(bytes, Options) ?? throw new JsonException("Empty export.");
    }

    private static bool ValidSources(SourcePin[] pins, IReadOnlyDictionary<string, string>? expected)
    {
        if (pins is not { Length: >= 1 and <= 3 } || expected is not null && expected.Count != pins.Length)
            return false;
        string? previous = null;
        foreach (var pin in pins)
        {
            if (pin is null || !ValidPath(pin.Path) || string.CompareOrdinal(previous, pin.Path) >= 0 ||
                !Matches(pin.Bytes, pin.Sha256) ||
                expected is not null && !expected.Any(pair => pair.Key == pin.Path && pair.Value == pin.Sha256))
                return false;
            previous = pin.Path;
        }
        return true;
    }

    private static bool ValidRefusal(Wire wire) =>
        wire.RefusalCode is null && wire.RefusalReason is null ||
        ValidText(wire.RefusalCode) && ValidText(wire.RefusalReason);

    public static byte[] Serialize(NopReaderReadyExportV1 value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.SourcePins.IsDefaultOrEmpty || value.SourcePins.Length > 3 ||
            value.CanonicalBytes.IsDefaultOrEmpty || value.CanonicalBytes.Length > ArtifactLimit)
            throw new InvalidDataException("Invalid ReaderReady payload size.");

        // Step and ProcessOp often share Cpu.cs. File identity is the path, not the digest.
        var byPath = new SortedDictionary<string, SourcePin>(StringComparer.Ordinal);
        foreach (var pin in value.SourcePins)
        {
            if (pin is null || !ValidPath(pin.Path) || pin.Bytes.IsDefaultOrEmpty || pin.Bytes.Length > ArtifactLimit)
                throw new InvalidDataException("Invalid ReaderReady source pin.");
            if (byPath.TryGetValue(pin.Path, out var previous))
            {
                if (pin.Sha256 != previous.Sha256 || !pin.Bytes.AsSpan().SequenceEqual(previous.Bytes))
                    throw new InvalidDataException("Conflicting ReaderReady sources for one path.");
                continue;
            }
            byPath.Add(pin.Path, new(pin.Path, pin.Bytes.ToArray(), pin.Sha256));
        }

        var wire = new Wire(value.SchemaVersion, value.AttemptId, value.OwnerId, value.CustodyId,
            byPath.Values.ToArray(), value.CanonicalBytes.ToArray(), value.CanonicalSha256,
            value.CanScheduleSta, value.CanMaterializeHwir, value.RefusalCode, value.RefusalReason);
        Validate(wire);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(wire, Options);
        if (bytes.Length > EnvelopeLimit) throw new InvalidDataException("ReaderReady export exceeds its limit.");
        return bytes;
    }

    public static NopReaderReadyExportV1 Deserialize(ReadOnlySpan<byte> bytes)
    {
        Wire wire;
        try { wire = ReadWire(bytes); }
        catch (JsonException error) { throw new InvalidDataException("Invalid ReaderReady JSON.", error); }
        Validate(wire);
        if (!bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(wire, Options)))
            throw new InvalidDataException("ReaderReady export is not canonical.");
        return new(wire.SchemaVersion, wire.AttemptId, wire.OwnerId, wire.CustodyId,
            wire.SourcePins.Select(pin => new StepMemorySourceFilePin(pin.Path,
                ImmutableArray.CreateRange(pin.Bytes), pin.Sha256)).ToImmutableArray(),
            ImmutableArray.CreateRange(wire.CanonicalBytes), wire.CanonicalSha256,
            wire.CanScheduleSta, wire.CanMaterializeHwir, wire.RefusalCode, wire.RefusalReason);
    }

    public static NopReaderReadyExportV1 FromFacade(NopReaderReadyFacadeV1 facade)
    {
        ArgumentNullException.ThrowIfNull(facade);
        return new(NopReaderReadyExportV1.CurrentSchema, facade.AttemptId, facade.OwnerId, facade.CustodyId,
            facade.SourcePins, facade.CanonicalBytes, facade.CanonicalSha256,
            facade.CanScheduleSta, facade.CanMaterializeHwir);
    }

    private static void Validate(Wire wire)
    {
        if (wire.SchemaVersion != NopReaderReadyExportV1.CurrentSchema || wire.AttemptId == Guid.Empty ||
            !ValidText(wire.OwnerId) || !ValidText(wire.CustodyId) ||
            wire.CanScheduleSta || wire.CanMaterializeHwir || !ValidRefusal(wire) ||
            !Matches(wire.CanonicalBytes, wire.CanonicalSha256) || !ValidSources(wire.SourcePins, null))
            throw new InvalidDataException("ReaderReady export failed its schema, custody, capability or digest checks.");
    }
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Serialize one source-checked fetch-only candidate. Does not publish or grant authority.</summary>
    public bool TryExportNopReaderReadyV1(NopStepReaderRequestV1? request,
        string? ownerId, string? custodyId, out byte[]? exportBytes,
        out NopStepReaderRefusalV1? refusal, CancellationToken token = default)
    {
        exportBytes = null;
        if (!TryReadOwnedNopFacade(request, ownerId, custodyId,
                out var facade, out refusal, token) || facade is null)
            return false;
        token.ThrowIfCancellationRequested();
        try
        {
            var candidate = NopReaderReadyExportCodecV1.FromFacade(facade);
            var bytes = NopReaderReadyExportCodecV1.Serialize(candidate);
            token.ThrowIfCancellationRequested();
            exportBytes = bytes;
            return true;
        }
        catch (InvalidDataException error)
        {
            refusal = new("FG03-NOP-EXPORT", error.Message);
            return false;
        }
    }
}
