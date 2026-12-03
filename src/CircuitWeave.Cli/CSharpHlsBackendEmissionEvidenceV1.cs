using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>
/// Candidate-only producer handoff from canonical HWIR through the bounded
/// scalar MLIR/firtool workspace to the exact published RTL bytes. This is not
/// an independent RTL verification result or a source-to-signal location map.
/// </summary>
internal sealed record CSharpHlsBackendEmissionEvidenceV1(
    string Schema, string Status, string RootId, string ContractVersion, string ModuleName,
    CSharpHlsPublicationArtifactPinV1 Hwir, string ScalarAdmissionSha256, string MlirSha256,
    string FirtoolVersion, string FirtoolSha256, string FileListPath, string FileListSha256,
    string VersionAuditSha256, string ExportAuditSha256, string LoweringDigest,
    CSharpHlsPublicationArtifactPinV1 Rtl);

internal static class CSharpHlsBackendEmissionEvidenceCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-backend-emission-evidence/v1";
    public const string ArtifactId = "csharp-hls-backend-emission-evidence";
    public const string FileName = "csharp-hls-backend-emission-evidence.v1.json";
    public const int MaximumBytes = 64 * 1024;
    public const string ContractVersion = "cw-int08-scalar-files/v2";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsBackendEmissionEvidenceV1 evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Schema != Schema || evidence.Status != "CandidateOnly" ||
            !Id(evidence.RootId) || evidence.ContractVersion != ContractVersion ||
            !SafeModule(evidence.ModuleName) || evidence.FirtoolVersion != "1.160.0" ||
            evidence.FileListPath != evidence.ModuleName + ".f" ||
            evidence.Hwir is null || evidence.Rtl is null || !Pin(evidence.Hwir) || !Pin(evidence.Rtl) ||
            evidence.Hwir.ArtifactId != HwirArtifactId(evidence.RootId) ||
            !Digest(evidence.ScalarAdmissionSha256) || !Digest(evidence.MlirSha256) ||
            !Digest(evidence.FirtoolSha256) || !Digest(evidence.FileListSha256) ||
            !Digest(evidence.VersionAuditSha256) || !Digest(evidence.ExportAuditSha256) ||
            !Digest(evidence.LoweringDigest))
            throw new InvalidDataException("C# HLS backend-emission evidence is malformed or outside the candidate-only contract.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Json);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("C# HLS backend-emission evidence exceeds its 64 KiB bound.");
        return bytes;
    }

    private static bool Pin(CSharpHlsPublicationArtifactPinV1? pin) =>
        pin is not null && Id(pin.ArtifactId) && Digest(pin.Sha256);
    private static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.');
    private static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(ch => ch is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool SafeModule(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '$');
    private static string HwirArtifactId(string rootId) => "csharp-hls-design-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rootId))).ToLowerInvariant()[..32];
}
