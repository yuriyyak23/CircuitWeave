using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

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
            !string.Equals(evidence.CanonicalHwirSha256, evidence.Hwir.Sha256, StringComparison.Ordinal) ||
            evidence.RtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            evidence.RtlMapping != "Unmapped" ||
            (evidence.RtlStatus == "CandidateOnly") != (evidence.Rtl is not null) ||
            evidence.Rtl is not null && !Pin(evidence.Rtl))
            throw new InvalidDataException("C# HLS publication evidence is malformed or exceeds the v1 candidate-only contract.");

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, CanonicalJson);
        if (bytes.Length is < 1 or > MaxBytes)
            throw new InvalidDataException("C# HLS publication evidence exceeds its 64 KiB bound.");
        return bytes;
    }

    internal static bool Pin(CSharpHlsPublicationArtifactPinV1? value) =>
        value is not null && Id(value.ArtifactId) && Digest(value.Sha256);

    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.');

    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');
}

internal static class CSharpHlsPublicationEvidenceCodecV2
{
    public const string Schema = "circuitweave.csharp-hls-publication-evidence/v2";
    public const string ArtifactId = CSharpHlsPublicationEvidenceCodecV1.ArtifactId;
    public const string FileName = "csharp-hls-publication-evidence.v2.json";
    public const int MaxBytes = CSharpHlsPublicationEvidenceCodecV1.MaxBytes;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV1 evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Schema != Schema || evidence.RtlMapping != "Unmapped")
            throw new InvalidDataException("C# HLS publication evidence is malformed or exceeds the v2 candidate-only contract.");
        _ = CSharpHlsPublicationEvidenceCodecV1.Serialize(evidence with
        {
            Schema = CSharpHlsPublicationEvidenceCodecV1.Schema,
            RtlMapping = "Unmapped"
        });
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Json);
        if (bytes.Length is < 1 or > MaxBytes)
            throw new InvalidDataException("C# HLS publication evidence exceeds its 64 KiB bound.");
        return bytes;
    }
}

/// <summary>
/// The atomic receipt is part of the manifest and carries the same bounded producer
/// identity and artifact pins as publication evidence. Manifest and Studio snapshot
/// digests live in the post-publication receipt envelope to avoid self-reference.
/// </summary>
internal static class CSharpHlsAtomicProducerReceiptCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-atomic-receipt/v1";
    public const string ArtifactId = "csharp-hls-atomic-receipt";
    public const string FileName = "csharp-hls-atomic-receipt.v1.json";

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV1 evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        // Reuse the publication-evidence contract validation so the receipt cannot
        // weaken any identity, artifact-pin, status, or size invariant.
        _ = CSharpHlsPublicationEvidenceCodecV1.Serialize(evidence);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence with { Schema = Schema }, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = false,
            MaxDepth = 8
        });
        if (bytes.Length is < 1 or > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Atomic producer receipt exceeds its 512 KiB bound.");
        return bytes;
    }
}

internal sealed record CSharpHlsAtomicProducerReceiptV2(
    string Schema, string Status, string VerificationStatus, string RequestSha256, string? CaptureSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string SnapshotSha256, string CompanionSha256,
    CSharpHlsPublicationArtifactPinV1 SourceInventory, CSharpHlsPublicationArtifactPinV1 CapturedSources,
    CSharpHlsPublicationArtifactPinV1 SourceClassification, string RootId, string CanonicalHwirSha256,
    CSharpHlsPublicationArtifactPinV1 Hwir, CSharpHlsPublicationArtifactPinV1 DesignIndex,
    string? RtlStatus, string? RtlMapping, CSharpHlsPublicationArtifactPinV1? Rtl,
    CSharpHlsPublicationArtifactPinV1 RtlLocationMap);

internal static class CSharpHlsAtomicProducerReceiptCodecV2
{
    public const string Schema = "circuitweave.csharp-hls-atomic-receipt/v2";
    public const string ArtifactId = "csharp-hls-atomic-receipt";
    public const string FileName = "csharp-hls-atomic-receipt.v2.json";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV1 evidence,
        CSharpHlsPublicationArtifactPinV1 rtlLocationMap)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        _ = CSharpHlsPublicationEvidenceCodecV1.Serialize(evidence);
        if (evidence.RtlMapping != "Unmapped")
            throw new InvalidDataException("Atomic receipt v2 only permits Unmapped RTL lineage.");
        if (rtlLocationMap.ArtifactId != CSharpHlsRtlLocationMapCodecV1.ArtifactId ||
            rtlLocationMap.Sha256.Length != 64 || rtlLocationMap.Sha256.Any(ch => ch is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Atomic receipt v2 RTL location-map pin is malformed.");
        CSharpHlsAtomicProducerReceiptV2 receipt = new(Schema, evidence.Status, evidence.VerificationStatus,
            evidence.RequestSha256, evidence.CaptureSha256, evidence.ProducerImageSha256,
            evidence.ProducerSourceSnapshotSha256, evidence.SnapshotSha256, evidence.CompanionSha256,
            evidence.SourceInventory, evidence.CapturedSources, evidence.SourceClassification, evidence.RootId,
            evidence.CanonicalHwirSha256, evidence.Hwir, evidence.DesignIndex, evidence.RtlStatus,
            evidence.RtlMapping, evidence.Rtl, rtlLocationMap);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, Json);
        if (bytes.Length is < 1 or > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Atomic producer receipt v2 exceeds its 512 KiB bound.");
        return bytes;
    }
}

internal static class CSharpHlsAtomicProducerReceiptCodecV3
{
    public const string Schema = "circuitweave.csharp-hls-atomic-receipt/v3";
    public const string ArtifactId = "csharp-hls-atomic-receipt";
    public const string FileName = "csharp-hls-atomic-receipt.v3.json";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV1 evidence,
        CSharpHlsPublicationArtifactPinV1 rtlLocationMap)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        _ = CSharpHlsPublicationEvidenceCodecV2.Serialize(evidence);
        if (evidence.RtlMapping != "Unmapped")
            throw new InvalidDataException("Atomic receipt v3 only permits Unmapped RTL lineage until independent source-to-RTL evidence has a versioned receipt contract.");
        if (rtlLocationMap.ArtifactId != CSharpHlsRtlLocationMapCodecV1.ArtifactId ||
            rtlLocationMap.Sha256.Length != 64 || rtlLocationMap.Sha256.Any(ch => ch is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("Atomic receipt v3 RTL location-map pin is malformed.");
        CSharpHlsAtomicProducerReceiptV2 receipt = new(Schema, evidence.Status, evidence.VerificationStatus,
            evidence.RequestSha256, evidence.CaptureSha256, evidence.ProducerImageSha256,
            evidence.ProducerSourceSnapshotSha256, evidence.SnapshotSha256, evidence.CompanionSha256,
            evidence.SourceInventory, evidence.CapturedSources, evidence.SourceClassification, evidence.RootId,
            evidence.CanonicalHwirSha256, evidence.Hwir, evidence.DesignIndex, evidence.RtlStatus,
            evidence.RtlMapping, evidence.Rtl, rtlLocationMap);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, Json);
        if (bytes.Length is < 1 or > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Atomic producer receipt v3 exceeds its 512 KiB bound.");
        return bytes;
    }
}

internal sealed record CSharpHlsPublicationEvidenceV3(
    string Schema, string Status, string VerificationStatus, string RequestSha256, string? CaptureSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string SnapshotSha256, string CompanionSha256,
    CSharpHlsPublicationArtifactPinV1 SourceInventory, CSharpHlsPublicationArtifactPinV1 CapturedSources,
    CSharpHlsPublicationArtifactPinV1 SourceClassification, string RootId, string CanonicalHwirSha256,
    CSharpHlsPublicationArtifactPinV1 Hwir, CSharpHlsPublicationArtifactPinV1 DesignIndex,
    string? RtlStatus, string? RtlMapping, CSharpHlsPublicationArtifactPinV1? Rtl,
    CSharpHlsPublicationArtifactPinV1 RtlLocationMap);

internal static class CSharpHlsPublicationEvidenceCodecV3
{
    public const string Schema = "circuitweave.csharp-hls-publication-evidence/v3";
    public const string ArtifactId = CSharpHlsPublicationEvidenceCodecV1.ArtifactId;
    public const string FileName = "csharp-hls-publication-evidence.v3.json";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV3 evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Schema != Schema || evidence.Status != "CandidateOnly" ||
            evidence.VerificationStatus != "NotRun" || !Digest(evidence.RequestSha256) ||
            evidence.CaptureSha256 is not null && !Digest(evidence.CaptureSha256) ||
            !Digest(evidence.ProducerImageSha256) || !Digest(evidence.ProducerSourceSnapshotSha256) ||
            !Digest(evidence.SnapshotSha256) || !Digest(evidence.CompanionSha256) ||
            !Id(evidence.RootId) || !Digest(evidence.CanonicalHwirSha256) ||
            !Pin(evidence.SourceInventory) || !Pin(evidence.CapturedSources) || !Pin(evidence.SourceClassification) ||
            !Pin(evidence.Hwir) || !Pin(evidence.DesignIndex) || !Pin(evidence.RtlLocationMap) ||
            evidence.CanonicalHwirSha256 != evidence.Hwir.Sha256 ||
            evidence.RtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
            evidence.RtlMapping != "Unmapped" ||
            (evidence.RtlStatus == "CandidateOnly") != (evidence.Rtl is not null) ||
            evidence.Rtl is not null && !Pin(evidence.Rtl))
            throw new InvalidDataException("C# HLS publication evidence v3 is malformed.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Json);
        if (bytes.Length is < 1 or > CSharpHlsPublicationEvidenceCodecV1.MaxBytes)
            throw new InvalidDataException("C# HLS publication evidence v3 exceeds its 64 KiB bound.");
        return bytes;
    }

    private static bool Pin(CSharpHlsPublicationArtifactPinV1? pin) => pin is not null && Id(pin.ArtifactId) && Digest(pin.Sha256);
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } && value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.');
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');
}

internal sealed record CSharpHlsAtomicProducerReceiptV4(
    string Schema, string Status, string VerificationStatus, string RequestSha256, string? CaptureSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string SnapshotSha256, string CompanionSha256,
    CSharpHlsPublicationArtifactPinV1 SourceInventory, CSharpHlsPublicationArtifactPinV1 CapturedSources,
    CSharpHlsPublicationArtifactPinV1 SourceClassification, string RootId, string CanonicalHwirSha256,
    CSharpHlsPublicationArtifactPinV1 Hwir, CSharpHlsPublicationArtifactPinV1 DesignIndex,
    string? RtlStatus, string? RtlMapping, CSharpHlsPublicationArtifactPinV1? Rtl,
    CSharpHlsPublicationArtifactPinV1 RtlLocationMap);

internal static class CSharpHlsAtomicProducerReceiptCodecV4
{
    public const string Schema = "circuitweave.csharp-hls-atomic-receipt/v4";
    public const string ArtifactId = CSharpHlsAtomicProducerReceiptCodecV3.ArtifactId;
    public const string FileName = "csharp-hls-atomic-receipt.v4.json";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV3 evidence)
    {
        _ = CSharpHlsPublicationEvidenceCodecV3.Serialize(evidence);
        CSharpHlsAtomicProducerReceiptV4 receipt = new(Schema, evidence.Status, evidence.VerificationStatus,
            evidence.RequestSha256, evidence.CaptureSha256, evidence.ProducerImageSha256,
            evidence.ProducerSourceSnapshotSha256, evidence.SnapshotSha256, evidence.CompanionSha256,
            evidence.SourceInventory, evidence.CapturedSources, evidence.SourceClassification, evidence.RootId,
            evidence.CanonicalHwirSha256, evidence.Hwir, evidence.DesignIndex, evidence.RtlStatus,
            evidence.RtlMapping, evidence.Rtl, evidence.RtlLocationMap);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, Json);
        if (bytes.Length is < 1 or > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Atomic producer receipt v4 exceeds its 512 KiB bound.");
        return bytes;
    }
}

internal sealed record CSharpHlsAtomicProducerReceiptV5(
    string Schema, string Status, string VerificationStatus, string RequestSha256, string? CaptureSha256,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256, string SnapshotSha256, string CompanionSha256,
    CSharpHlsPublicationArtifactPinV1 SourceInventory, CSharpHlsPublicationArtifactPinV1 CapturedSources,
    CSharpHlsPublicationArtifactPinV1 SourceClassification, string RootId, string CanonicalHwirSha256,
    CSharpHlsPublicationArtifactPinV1 Hwir, CSharpHlsPublicationArtifactPinV1 DesignIndex,
    string? RtlStatus, string? RtlMapping, CSharpHlsPublicationArtifactPinV1? Rtl,
    CSharpHlsPublicationArtifactPinV1 RtlLocationMap,
    CSharpHlsPublicationArtifactPinV1? BackendEmission);

internal static class CSharpHlsAtomicProducerReceiptCodecV5
{
    public const string Schema = "circuitweave.csharp-hls-atomic-receipt/v5";
    public const string ArtifactId = CSharpHlsAtomicProducerReceiptCodecV4.ArtifactId;
    public const string FileName = "csharp-hls-atomic-receipt.v5.json";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsPublicationEvidenceV3 evidence,
        CSharpHlsPublicationArtifactPinV1? backendEmission)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        _ = CSharpHlsPublicationEvidenceCodecV3.Serialize(evidence);
        if (evidence.RtlMapping != "Unmapped" ||
            (evidence.RtlStatus == "CandidateOnly") != (backendEmission is not null) ||
            backendEmission is not null &&
                (backendEmission.ArtifactId != CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId ||
                 backendEmission.Sha256.Length != 64 || backendEmission.Sha256.Any(ch => ch is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw new InvalidDataException("Atomic receipt v5 requires Unmapped RTL locations and a matching backend-emission pin exactly when candidate RTL is present.");
        CSharpHlsAtomicProducerReceiptV5 receipt = new(Schema, evidence.Status, evidence.VerificationStatus,
            evidence.RequestSha256, evidence.CaptureSha256, evidence.ProducerImageSha256,
            evidence.ProducerSourceSnapshotSha256, evidence.SnapshotSha256, evidence.CompanionSha256,
            evidence.SourceInventory, evidence.CapturedSources, evidence.SourceClassification, evidence.RootId,
            evidence.CanonicalHwirSha256, evidence.Hwir, evidence.DesignIndex, evidence.RtlStatus,
            evidence.RtlMapping, evidence.Rtl, evidence.RtlLocationMap, backendEmission);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, Json);
        if (bytes.Length is < 1 or > CSharpHlsProducerReceiptContractV1.MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Atomic producer receipt v5 exceeds its 512 KiB bound.");
        return bytes;
    }
}
