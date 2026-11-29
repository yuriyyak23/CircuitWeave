using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

/// <summary>One exact backend-location candidate, or an explicit fail-closed unmapped root.</summary>
public sealed record CSharpHlsRtlLocationRowV1(
    string RootId, string Status, string? Reason,
    string? SymbolIdentitySha256, string? SourcePath, string? SourceSha256,
    int? SourceSpanStart, int? SourceSpanLength, string? SourceSpanSha256,
    int? SourceLine, int? SourceColumn,
    string? HwirArtifactId, string? CanonicalHwirSha256, string? HwirOutputNodeId,
    string? RtlArtifactId, string? RtlArtifactSha256, string? RtlModule, string? RtlSignal,
    int? RtlLine, int? RtlColumn);

/// <summary>Versioned manifest-member contract binding a C# root/output drive to a backend RTL location.</summary>
public sealed record CSharpHlsRtlLocationMapV1(
    string Schema, string SnapshotSha256, string CompanionSha256,
    IReadOnlyList<CSharpHlsRtlLocationRowV1> Roots);

public static class CSharpHlsRtlLocationMapCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-rtl-location-map/v1";
    public const string ArtifactId = "csharp-hls-rtl-location-map";
    public const string FileName = "csharp-hls-rtl-location-map.v1.json";
    public const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
        MaxDepth = 12
    };

    public static byte[] Serialize(CSharpHlsRtlLocationMapV1 map)
    {
        ArgumentNullException.ThrowIfNull(map);
        CSharpHlsRtlLocationMapV1 canonical = map with
        { Roots = map.Roots.OrderBy(row => row.RootId, StringComparer.Ordinal).ToArray() };
        Validate(canonical);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(canonical, Json);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("RTL location map exceeds 2 MiB.");
        return bytes;
    }

    public static CSharpHlsRtlLocationMapV1 Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("RTL location map size is outside limits.");
        CSharpHlsRtlLocationMapV1 map = JsonSerializer.Deserialize<CSharpHlsRtlLocationMapV1>(bytes, Json)
            ?? throw new InvalidDataException("RTL location map is empty.");
        Validate(map);
        if (!bytes.SequenceEqual(Serialize(map))) throw new InvalidDataException("RTL location map is not canonical JSON.");
        return map;
    }

    public static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Validate(CSharpHlsRtlLocationMapV1 map)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
        static bool Id(string? value) => value is { Length: > 0 and <= 128 } &&
            value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        static bool RootId(string? value) => value is { Length: > 0 and <= 128 } &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');
        static bool Path(string? value) => value is { Length: > 0 and <= 4096 } && !value.StartsWith('/') &&
            !value.Contains('\\') && !value.Contains(':') && value.Split('/').All(part => part is not ("" or "." or "..")) &&
            !value.Any(char.IsControl);
        if (map.Schema != Schema || !Digest(map.SnapshotSha256) || !Digest(map.CompanionSha256) ||
            map.Roots is null || map.Roots.Count is < 1 or > 60 || map.Roots.Any(row => row is null) ||
            map.Roots.Select(row => row.RootId).Distinct(StringComparer.Ordinal).Count() != map.Roots.Count ||
            !map.Roots.SequenceEqual(map.Roots.OrderBy(row => row.RootId, StringComparer.Ordinal)))
            throw new InvalidDataException("RTL location map identity, canonical order or root bound is invalid.");

        foreach (CSharpHlsRtlLocationRowV1 row in map.Roots)
        {
            if (!RootId(row.RootId) || row.Status is not ("ExactLocationCandidate" or "Unmapped"))
                throw new InvalidDataException("RTL location map root status or ID is invalid.");
            bool exact = row.Status == "ExactLocationCandidate";
            if (exact)
            {
                if (row.Reason is not null || !Digest(row.SymbolIdentitySha256) || !Path(row.SourcePath) ||
                    !Digest(row.SourceSha256) || row.SourceSpanStart is < 0 || row.SourceSpanLength is < 1 or > 4 * 1024 * 1024 ||
                    !Digest(row.SourceSpanSha256) || row.SourceLine is < 1 || row.SourceColumn is < 1 ||
                    !Id(row.HwirArtifactId) || !Digest(row.CanonicalHwirSha256) ||
                    string.IsNullOrWhiteSpace(row.HwirOutputNodeId) || row.HwirOutputNodeId.Length > 512 ||
                    !Id(row.RtlArtifactId) || !Digest(row.RtlArtifactSha256) || !SafeName(row.RtlModule) ||
                    row.RtlSignal != "result" || row.RtlLine is < 1 || row.RtlColumn is < 1)
                    throw new InvalidDataException("Exact RTL location row is incomplete or malformed.");
            }
            else if (row.Reason is not { Length: > 0 and <= 512 } ||
                row.SymbolIdentitySha256 is not null || row.SourcePath is not null || row.SourceSha256 is not null ||
                row.SourceSpanStart is not null || row.SourceSpanLength is not null || row.SourceSpanSha256 is not null ||
                row.SourceLine is not null || row.SourceColumn is not null || row.HwirArtifactId is not null ||
                row.CanonicalHwirSha256 is not null || row.HwirOutputNodeId is not null || row.RtlArtifactId is not null ||
                row.RtlArtifactSha256 is not null || row.RtlModule is not null || row.RtlSignal is not null ||
                row.RtlLine is not null || row.RtlColumn is not null)
                throw new InvalidDataException("Unmapped RTL location row must contain only a bounded reason.");
        }
    }

    private static bool SafeName(string? value) => value is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$');
}
