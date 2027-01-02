using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Core-owned canonical wire codec for the ReaderReady candidate envelope.</summary>
public static class NopReaderReadyExportCodecV1
{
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

    public sealed record ExpectedContext(Guid AttemptId, string OwnerId, string CustodyId,
        string CanonicalSha256, IReadOnlyDictionary<string, string> SourcePathSha256,
        IReadOnlyDictionary<string, ImmutableArray<byte>> SourcePathBytes,
        ImmutableArray<byte> CanonicalBytes);

    public static byte[] Serialize(NopReaderReadyExportV1 value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Wire wire = ToWire(value);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(wire, Options);
        if (bytes.Length > EnvelopeLimit)
            throw new InvalidDataException("NOP ReaderReady export exceeds the envelope limit.");
        return bytes;
    }

    public static NopReaderReadyExportV1 Deserialize(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > EnvelopeLimit)
            throw new InvalidDataException("NOP ReaderReady export exceeds the envelope limit.");
        byte[] frozen = bytes.ToArray();
        Preflight(frozen);
        Wire wire;
        try
        {
            wire = JsonSerializer.Deserialize<Wire>(frozen, Options) ??
                throw new InvalidDataException("NOP ReaderReady export is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("NOP ReaderReady export JSON is invalid.", exception);
        }
        Validate(wire);
        NopReaderReadyExportV1 result = new(wire.SchemaVersion, wire.AttemptId, wire.OwnerId, wire.CustodyId,
            wire.SourcePins.Select(pin => new StepMemorySourceFilePin(pin.Path,
                ImmutableArray.CreateRange(pin.Bytes), pin.Sha256)).ToImmutableArray(),
            ImmutableArray.CreateRange(wire.CanonicalBytes), wire.CanonicalSha256,
            wire.CanScheduleSta, wire.CanMaterializeHwir, wire.RefusalCode, wire.RefusalReason);
        if (!Serialize(result).AsSpan().SequenceEqual(frozen))
            throw new InvalidDataException("NOP ReaderReady export is not canonical.");
        return result;
    }

    private static Wire ToWire(NopReaderReadyExportV1 value)
    {
        if (value.SchemaVersion != NopReaderReadyExportV1.CurrentSchema || value.AttemptId == Guid.Empty ||
            !ValidText(value.OwnerId) || !ValidText(value.CustodyId))
            throw new InvalidDataException("NOP ReaderReady export identity or schema is invalid.");
        if (value.CanScheduleSta || value.CanMaterializeHwir)
            throw new InvalidDataException("NOP ReaderReady capability flags must remain false.");
        if (value.RefusalCode is null != (value.RefusalReason is null) ||
            value.RefusalCode is not null && !ValidText(value.RefusalCode) ||
            value.RefusalReason is not null && !ValidText(value.RefusalReason))
            throw new InvalidDataException("NOP ReaderReady refusal metadata must be paired.");
        if (value.CanonicalBytes.IsDefaultOrEmpty || value.CanonicalBytes.Length > ArtifactLimit ||
            !Matches(value.CanonicalBytes.AsSpan(), value.CanonicalSha256))
            throw new InvalidDataException("NOP ReaderReady canonical bytes do not match their digest.");
        if (value.SourcePins is not { Length: >= 1 and <= 3 } ||
            value.SourcePins.Any(pin => pin is null || !ValidPath(pin.Path) ||
                pin.Bytes.IsDefaultOrEmpty || pin.Bytes.Length > ArtifactLimit ||
                !Matches(pin.Bytes.AsSpan(), pin.Sha256)) ||
            value.SourcePins.Select(pin => pin.Path).Distinct(StringComparer.Ordinal).Count() != value.SourcePins.Length)
            throw new InvalidDataException("NOP ReaderReady source pins are invalid.");
        StepMemorySourceFilePin[] ordered = value.SourcePins.OrderBy(pin => pin.Path, StringComparer.Ordinal).ToArray();
        if (!ordered.Select(pin => pin.Path).SequenceEqual(value.SourcePins.Select(pin => pin.Path), StringComparer.Ordinal))
            throw new InvalidDataException("NOP ReaderReady source pins must be in canonical path order.");
        return new(value.SchemaVersion, value.AttemptId, value.OwnerId, value.CustodyId,
            ordered.Select(pin => new SourcePin(pin.Path, pin.Bytes.ToArray(), pin.Sha256)).ToArray(),
            value.CanonicalBytes.ToArray(), value.CanonicalSha256, false, false,
            value.RefusalCode, value.RefusalReason);
    }

    private static void Validate(Wire wire)
    {
        if (wire.SourcePins is null || wire.SourcePins.Any(pin => pin is null || pin.Bytes is null) ||
            wire.CanonicalBytes is null)
            throw new InvalidDataException("NOP ReaderReady export is missing byte collections.");
        _ = ToWire(new NopReaderReadyExportV1(wire.SchemaVersion, wire.AttemptId, wire.OwnerId, wire.CustodyId,
            wire.SourcePins.Select(pin => new StepMemorySourceFilePin(pin.Path,
                ImmutableArray.CreateRange(pin.Bytes), pin.Sha256)).ToImmutableArray(),
            ImmutableArray.CreateRange(wire.CanonicalBytes), wire.CanonicalSha256,
            wire.CanScheduleSta, wire.CanMaterializeHwir, wire.RefusalCode, wire.RefusalReason));
    }

    private static bool Matches(ReadOnlySpan<byte> bytes, string? digest) =>
        digest is { Length: 64 } &&
        string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), digest, StringComparison.Ordinal);

    private static bool ValidText(string? value) =>
        value is { Length: > 0 and <= 4096 } && !string.IsNullOrWhiteSpace(value) && !value.Contains('\0');

    private static bool ValidPath(string? path) =>
        ValidText(path) && !path!.Contains('\\') && !path.Contains(':') &&
        path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static void Preflight(ReadOnlySpan<byte> bytes)
    {
        try
        {
            Utf8JsonReader reader = new(bytes, new JsonReaderOptions { MaxDepth = 16 });
            bool sourcePinsProperty = false;
            bool inSourcePins = false;
            int sourcePinCount = 0;
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName)
                {
                    sourcePinsProperty = reader.ValueTextEquals("sourcePins");
                    continue;
                }
                if (reader.TokenType == JsonTokenType.StartArray && sourcePinsProperty)
                {
                    inSourcePins = true;
                    sourcePinsProperty = false;
                    continue;
                }
                if (inSourcePins && reader.TokenType == JsonTokenType.StartObject && reader.CurrentDepth == 2 &&
                    ++sourcePinCount > 3)
                    throw new InvalidDataException("NOP ReaderReady source-pin count exceeds the limit.");
                if (reader.TokenType == JsonTokenType.EndArray && inSourcePins)
                    inSourcePins = false;
                if (reader.TokenType == JsonTokenType.String &&
                    reader.ValueSpan.Length > 4 * ((ArtifactLimit + 2) / 3))
                    throw new InvalidDataException("NOP ReaderReady encoded artifact exceeds the limit.");
                sourcePinsProperty = false;
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("NOP ReaderReady export JSON is invalid.", exception);
        }
    }

    /// <summary>Exports one already validated Core facade without changing its capability scope.</summary>
    public static byte[] Export(NopReaderReadyFacadeV1 facade)
    {
        ArgumentNullException.ThrowIfNull(facade);
        if (facade.AttemptId == Guid.Empty || facade.Admission is null ||
            facade.Admission.AttemptId != facade.AttemptId ||
            facade.CanScheduleSta || facade.CanMaterializeHwir ||
            facade.Admission.CanScheduleSta || facade.Admission.CanMaterializeHwir ||
            facade.SourcePins.IsDefaultOrEmpty)
            throw new InvalidDataException("NOP ReaderReady facade is not an exportable CandidateOnly result.");
        return Serialize(new NopReaderReadyExportV1(
            NopReaderReadyExportV1.CurrentSchema, facade.AttemptId, facade.OwnerId, facade.CustodyId,
            facade.SourcePins, facade.CanonicalBytes, facade.CanonicalSha256,
            facade.CanScheduleSta, facade.CanMaterializeHwir));
    }

    public static bool TryExport(NopReaderReadyFacadeV1? facade, out byte[]? bytes,
        out NopStepReaderRefusalV1? refusal)
    {
        bytes = null;
        try
        {
            bytes = Export(facade ?? throw new InvalidDataException("NOP ReaderReady facade is required."));
            refusal = null;
            return true;
        }
        catch (InvalidDataException exception)
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-EXPORT", exception.Message);
            return false;
        }
    }

    public static bool TryDeserialize(ReadOnlySpan<byte> bytes,
        out NopReaderReadyExportV1? value, out NopStepReaderRefusalV1? refusal)
    {
        value = null;
        try
        {
            value = Deserialize(bytes);
            refusal = null;
            return true;
        }
        catch (InvalidDataException exception)
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-IMPORT", exception.Message);
            return false;
        }
    }

    public static bool TryDeserialize(ReadOnlySpan<byte> bytes, ExpectedContext? expected,
        out NopReaderReadyExportV1? value, out NopStepReaderRefusalV1? refusal)
    {
        value = null;
        if (expected?.SourcePathSha256 is not { Count: >= 1 and <= 3 } ||
            expected.SourcePathBytes is not { Count: >= 1 and <= 3 } ||
            expected.CanonicalBytes.IsDefaultOrEmpty || expected.CanonicalBytes.Length > ArtifactLimit)
        {
            value = null;
            refusal = new NopStepReaderRefusalV1("FG03-NOP-EXPECTED",
                "ReaderReady expected source context is incomplete.");
            return false;
        }
        Dictionary<string, string> expectedSha;
        Dictionary<string, ImmutableArray<byte>> expectedBytes;
        try
        {
            expectedSha = expected.SourcePathSha256.Take(4).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var sourceEntries = expected.SourcePathBytes.Take(4).ToArray();
            if (expectedSha.Count is < 1 or > 3 || sourceEntries.Length != expectedSha.Count ||
                sourceEntries.Any(pair => pair.Value.IsDefaultOrEmpty || pair.Value.Length > ArtifactLimit))
                throw new InvalidDataException("Expected source context exceeds its bounds.");
            expectedBytes = sourceEntries.ToDictionary(pair => pair.Key,
                pair => ImmutableArray.Create<byte>(pair.Value.AsSpan()), StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-EXPECTED", "ReaderReady expected context is invalid: " + ex.Message);
            return false;
        }
        ImmutableArray<byte> canonicalExpected = ImmutableArray.Create<byte>(expected.CanonicalBytes.AsSpan());
        if (!TryDeserialize(bytes, out value, out refusal) || value is null)
            return false;
        if (expected.AttemptId == Guid.Empty ||
            !ValidText(expected.OwnerId) || !ValidText(expected.CustodyId) ||
            expected.CanonicalSha256 is not { Length: 64 } ||
            expectedSha.Count is < 1 or > 3 || expectedBytes.Count != expectedSha.Count ||
            expectedSha.Keys.Any(path => !ValidPath(path) || !expectedBytes.ContainsKey(path)) ||
            value.AttemptId != expected.AttemptId || value.OwnerId != expected.OwnerId ||
            value.CustodyId != expected.CustodyId || value.CanonicalSha256 != expected.CanonicalSha256 ||
            value.SourcePins.Length != expectedSha.Count ||
            value.SourcePins.Any(pin => !expectedSha.TryGetValue(pin.Path, out string? digest) ||
                !string.Equals(digest, pin.Sha256, StringComparison.Ordinal) ||
                (!expectedBytes.TryGetValue(pin.Path, out ImmutableArray<byte> sourceBytes) ||
                 sourceBytes.IsDefaultOrEmpty ||
                 !string.Equals(Convert.ToHexStringLower(SHA256.HashData(sourceBytes.AsSpan())), digest,
                     StringComparison.Ordinal) ||
                 !sourceBytes.AsSpan().SequenceEqual(pin.Bytes.AsSpan()))) ||
            canonicalExpected.IsDefaultOrEmpty ||
            !string.Equals(Convert.ToHexStringLower(SHA256.HashData(canonicalExpected.AsSpan())),
                expected.CanonicalSha256, StringComparison.Ordinal) ||
            !canonicalExpected.AsSpan().SequenceEqual(value.CanonicalBytes.AsSpan()))
        {
            value = null;
            refusal = new NopStepReaderRefusalV1("FG03-NOP-EXPECTED",
                "ReaderReady bytes do not match the independent expected context.");
            return false;
        }
        return true;
    }
}
