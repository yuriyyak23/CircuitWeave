using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsPublicationArtifactPinV1(string ArtifactId, string Sha256);

internal sealed record CSharpHlsPublicationEvidenceV1(
    string Schema,
    string Status,
    string VerificationStatus,
    string RequestSha256,
    string? CaptureSha256,
    string ProducerImageSha256,
    string ProducerSourceSnapshotSha256,
    string SnapshotSha256,
    string CompanionSha256,
    CSharpHlsPublicationArtifactPinV1 SourceInventory,
    CSharpHlsPublicationArtifactPinV1 CapturedSources,
    CSharpHlsPublicationArtifactPinV1 SourceClassification,
    string RootId,
    string CanonicalHwirSha256,
    CSharpHlsPublicationArtifactPinV1 Hwir,
    CSharpHlsPublicationArtifactPinV1 DesignIndex,
    string? RtlStatus,
    string? RtlMapping,
    CSharpHlsPublicationArtifactPinV1? Rtl);

internal static class CSharpHlsPublicationEvidenceCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-publication-evidence/v1";
    public const string ArtifactId = "csharp-hls-publication-evidence";
    public const string FileName = "csharp-hls-publication-evidence.v1.json";
    public const int MaxBytes = 64 * 1024;

    private static readonly JsonSerializerOptions CanonicalJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV1 evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Schema != Schema || evidence.Status != "CandidateOnly" ||
            evidence.VerificationStatus != "NotRun" || !Digest(evidence.RequestSha256) ||
            evidence.CaptureSha256 is not null && !Digest(evidence.CaptureSha256) ||
            !Digest(evidence.ProducerImageSha256) || !Digest(evidence.ProducerSourceSnapshotSha256) ||
            !Digest(evidence.SnapshotSha256) || !Digest(evidence.CompanionSha256) ||
            !Id(evidence.RootId) || !Digest(evidence.CanonicalHwirSha256) ||
            !Pin(evidence.SourceInventory) || !Pin(evidence.CapturedSources) ||
            !Pin(evidence.SourceClassification) || !Pin(evidence.Hwir) || !Pin(evidence.DesignIndex) ||
            evidence.RtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") || evidence.RtlMapping != "Unmapped" ||
            (evidence.RtlStatus == "CandidateOnly") != (evidence.Rtl is not null) ||
            evidence.Rtl is not null && !Pin(evidence.Rtl))
            throw new InvalidDataException("C# HLS publication evidence is malformed or exceeds the v1 candidate-only contract.");

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, CanonicalJson);
        if (bytes.Length is < 1 or > MaxBytes)
            throw new InvalidDataException("C# HLS publication evidence exceeds its 64 KiB bound.");
        return bytes;
    }

    private static bool Pin(CSharpHlsPublicationArtifactPinV1? value) =>
        value is not null && Id(value.ArtifactId) && Digest(value.Sha256);

    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.');

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');
}
