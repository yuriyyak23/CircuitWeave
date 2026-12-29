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
        Wire wire;
        try
        {
            wire = JsonSerializer.Deserialize<Wire>(bytes, Options) ??
                throw new InvalidDataException("NOP ReaderReady export is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("NOP ReaderReady export JSON is invalid.", exception);
        }
        Validate(wire);
        return new(wire.SchemaVersion, wire.AttemptId, wire.OwnerId, wire.CustodyId,
            wire.SourcePins.Select(pin => new StepMemorySourceFilePin(pin.Path,
                ImmutableArray.CreateRange(pin.Bytes), pin.Sha256)).ToImmutableArray(),
            ImmutableArray.CreateRange(wire.CanonicalBytes), wire.CanonicalSha256,
            wire.CanScheduleSta, wire.CanMaterializeHwir, wire.RefusalCode, wire.RefusalReason);
    }

    private static Wire ToWire(NopReaderReadyExportV1 value)
    {
        if (value.SchemaVersion != NopReaderReadyExportV1.CurrentSchema || value.AttemptId == Guid.Empty ||
            string.IsNullOrWhiteSpace(value.OwnerId) || string.IsNullOrWhiteSpace(value.CustodyId))
            throw new InvalidDataException("NOP ReaderReady export identity or schema is invalid.");
        if (value.CanScheduleSta || value.CanMaterializeHwir)
            throw new InvalidDataException("NOP ReaderReady capability flags must remain false.");
        if (value.RefusalCode is null != (value.RefusalReason is null))
            throw new InvalidDataException("NOP ReaderReady refusal metadata must be paired.");
        if (value.CanonicalBytes.IsDefaultOrEmpty || value.CanonicalBytes.Length > ArtifactLimit ||
            !Matches(value.CanonicalBytes.AsSpan(), value.CanonicalSha256))
            throw new InvalidDataException("NOP ReaderReady canonical bytes do not match their digest.");
        if (value.SourcePins is not { Length: >= 1 and <= 3 } ||
            value.SourcePins.Select(pin => pin.Path).Distinct(StringComparer.Ordinal).Count() != value.SourcePins.Length ||
            value.SourcePins.Any(pin => pin is null || string.IsNullOrWhiteSpace(pin.Path) || pin.Path.Contains('\\') ||
                pin.Bytes.IsDefaultOrEmpty || pin.Bytes.Length > ArtifactLimit ||
                !Matches(pin.Bytes.AsSpan(), pin.Sha256)))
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
        if (wire.SourcePins is null || wire.CanonicalBytes is null)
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
}
