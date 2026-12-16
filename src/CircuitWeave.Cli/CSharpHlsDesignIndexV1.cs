using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsDesignDiagnosticV1(
    string Code, string Severity, string Message, string? SourcePath, int? Start, int? Length);

public sealed record CSharpHlsSourceHwirMappingV1(
    string SourcePath, string SourceSha256, int SourceSpanStart, int SourceSpanLength,
    string SourceSpanSha256, int SourceLine, int SourceColumn, string SourceSymbol,
    string SourceIdentitySha256, string SourceRole, string HwirElementKind, string HwirElementId,
    string CanonicalHwirSha256);

public sealed record CSharpHlsDesignIndexEntryV1(
    string RootId, string Status, string Code, string Message,
    string? SymbolIdentitySha256, string? SourcePath, string? SourceSha256,
    int? DeclarationStart, int? DeclarationLength, string? ModuleName,
    string? DesignArtifactId, string? DesignArtifactSha256,
    string? CanonicalHwirSha256, string? ValidatorDigest,
    string RtlStatus = "NotRun", string RtlMapping = "Unmapped",
    string? RtlArtifactId = null, string? RtlArtifactSha256 = null,
    string RtlCode = "CWHLS2100", string RtlMessage = "No qualified firtool pin was supplied.",
    IReadOnlyList<CSharpHlsDesignDiagnosticV1> Diagnostics = null!, bool DiagnosticsTruncated = false,
    string SourceHwirMappingStatus = "Unmapped",
    IReadOnlyList<CSharpHlsSourceHwirMappingV1> SourceHwirMappings = null!,
    int SourceHwirMappingsOmitted = 0);

public sealed record CSharpHlsDesignIndexV1(
    string Schema, string SnapshotSha256, string CompanionSha256, string DefaultRootId,
    IReadOnlyList<CSharpHlsDesignIndexEntryV1> Roots, string SourceOffsetUnit = "utf16");

public static class CSharpHlsDesignIndexCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-design-index/v3";
    public const int MaxRoots = 60; // 60 HWIR + up to 59 non-default RTL sidecars + four source/index artifacts <= 128.
    public const int MaxDiagnosticsPerRoot = 8;
    public const int MaxDiagnosticMessageLength = 512;
    public const int MaxSourceHwirMappingsPerRoot = 8192;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
        WriteIndented = false,
        MaxDepth = 12
    };

    public static byte[] Serialize(CSharpHlsDesignIndexV1 index) => SerializeCore(index, false);

    internal static byte[] SerializeTransition(CSharpHlsDesignIndexV1 index) => SerializeCore(index, true);

    private static byte[] SerializeCore(CSharpHlsDesignIndexV1 index, bool allowMappingOmission)
    {
        CSharpHlsDesignIndexV1 canonical = index with
        {
            Roots = index.Roots.Select(r => r with
                { SourceHwirMappings = r.SourceHwirMappings ?? Array.Empty<CSharpHlsSourceHwirMappingV1>() })
                .OrderBy(r => r.RootId, StringComparer.Ordinal).ToArray()
        };
        Validate(canonical);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(canonical, Options);
        if (bytes.Length > 2 * 1024 * 1024 && allowMappingOmission &&
            canonical.Roots is [{ RtlMapping: "Unmapped", SourceHwirMappings.Count: > 0 } root])
        {
            // Optional source navigation must not displace a valid transition publication.
            return Serialize(canonical with { Roots = [root with
            {
                SourceHwirMappingStatus = "Unmapped",
                SourceHwirMappingsOmitted = root.SourceHwirMappingsOmitted + root.SourceHwirMappings.Count,
                SourceHwirMappings = []
            }] });
        }
        if (bytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS design index exceeds 2 MiB.");
        return bytes;
    }

    public static CSharpHlsDesignIndexV1 Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS design index exceeds 2 MiB.");
        CSharpHlsDesignIndexV1 index = JsonSerializer.Deserialize<CSharpHlsDesignIndexV1>(bytes, Options)
            ?? throw new InvalidDataException("Empty C# HLS design index.");
        Validate(index);
        if (!bytes.SequenceEqual(Serialize(index)))
            throw new InvalidDataException("C# HLS design index is not canonical.");
        return index;
    }

    public static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static void Validate(CSharpHlsDesignIndexV1 index)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
        static bool ArtifactId(string? value) => value is { Length: > 0 and <= 128 } &&
            value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        static bool SafePath(string? value) => !string.IsNullOrWhiteSpace(value) && !value.StartsWith('/') &&
            !value.Contains('\\') && !value.Contains(':') && value.Split('/').All(p => p is not ("" or "." or ".."));
        if (index.Schema != Schema || !Digest(index.SnapshotSha256) || !Digest(index.CompanionSha256) ||
            string.IsNullOrWhiteSpace(index.DefaultRootId) || index.SourceOffsetUnit != "utf16" || index.Roots is null ||
            index.Roots.Count is < 1 or > MaxRoots || index.Roots.Any(r => r is null) ||
            index.Roots.Select(r => r.RootId).Distinct(StringComparer.Ordinal).Count() != index.Roots.Count ||
            index.Roots.Count(r => r.RootId == index.DefaultRootId && r.Status == "CandidateHwirPublished") != 1)
            throw new InvalidDataException("C# HLS design index identity, root bound or default root is invalid.");
        foreach (CSharpHlsDesignIndexEntryV1 root in index.Roots)
        {
            bool published = root.Status == "CandidateHwirPublished";
            if (string.IsNullOrWhiteSpace(root.RootId) || root.RootId.Length > 128 ||
                root.Status is not ("CandidateHwirPublished" or "NeedsContract" or "Refused") ||
                root.Code is null || root.Message is null || root.Code.Length > 64 || root.Message.Length > MaxDiagnosticMessageLength ||
                root.RtlStatus is not ("NotRun" or "CandidateOnly" or "Refused") ||
                root.RtlMapping is not ("Unmapped" or "ExactLocationCandidate") ||
                root.RtlMapping == "ExactLocationCandidate" && root.RtlStatus != "CandidateOnly" ||
                root.RtlCode is null || root.RtlCode.Length > 64 || root.RtlMessage is null || root.RtlMessage.Length > MaxDiagnosticMessageLength ||
                (root.RtlStatus == "CandidateOnly") != (ArtifactId(root.RtlArtifactId) && Digest(root.RtlArtifactSha256)) ||
                root.RtlStatus != "CandidateOnly" && (root.RtlArtifactId is not null || root.RtlArtifactSha256 is not null) ||
                root.Diagnostics is null || root.Diagnostics.Count > MaxDiagnosticsPerRoot || root.Diagnostics.Any(d =>
                    d is null || string.IsNullOrWhiteSpace(d.Code) || d.Code.Length > 64 ||
                    d.Severity is not ("Info" or "Warning" or "Error") ||
                    string.IsNullOrWhiteSpace(d.Message) || d.Message.Length > MaxDiagnosticMessageLength ||
                    d.SourcePath is not null && !SafePath(d.SourcePath) || d.Start is < 0 || d.Length is < 1) ||
                root.SymbolIdentitySha256 is not null && !Digest(root.SymbolIdentitySha256) ||
                root.SourceSha256 is not null && !Digest(root.SourceSha256) ||
                root.SourcePath is not null && !SafePath(root.SourcePath) ||
                root.DeclarationStart is < 0 || root.DeclarationLength is < 1 ||
                published != (ArtifactId(root.DesignArtifactId) && Digest(root.DesignArtifactSha256) &&
                    root.DesignArtifactSha256 == root.CanonicalHwirSha256 && Digest(root.ValidatorDigest)) ||
                !published && (root.DesignArtifactId is not null || root.DesignArtifactSha256 is not null ||
                    root.CanonicalHwirSha256 is not null || root.ValidatorDigest is not null) ||
                root.SourceHwirMappingStatus is not ("Partial" or "Unmapped") ||
                root.SourceHwirMappings is null || root.SourceHwirMappings.Count > MaxSourceHwirMappingsPerRoot ||
                root.SourceHwirMappingsOmitted is < 0 or > 100_000 ||
                (root.SourceHwirMappingStatus == "Unmapped" && root.SourceHwirMappings.Count != 0) ||
                (root.SourceHwirMappings.Count != 0 && root.SourceHwirMappingStatus != "Partial") ||
                (!published && (root.SourceHwirMappings.Count != 0 || root.SourceHwirMappingsOmitted != 0)) ||
                root.SourceHwirMappings.Any(m => m is null || !SafePath(m.SourcePath) ||
                    !Digest(m.SourceSha256) || m.SourceSpanStart < 0 || m.SourceSpanLength is < 1 or > 4 * 1024 * 1024 ||
                    !Digest(m.SourceSpanSha256) || m.SourceLine < 1 || m.SourceColumn < 1 ||
                    string.IsNullOrWhiteSpace(m.SourceSymbol) || m.SourceSymbol.Length > 1024 ||
                    !Digest(m.SourceIdentitySha256) || m.SourceRole is not ("Primary" or "DependencyBody") ||
                    m.HwirElementKind is not ("module" or "node") || string.IsNullOrWhiteSpace(m.HwirElementId) ||
                    m.HwirElementId.Length > 512 || m.HwirElementId.Any(c => char.IsControl(c) || c is '/' or '\\') ||
                    m.CanonicalHwirSha256 != root.CanonicalHwirSha256) ||
                root.SourceHwirMappings.Select(m => m.HwirElementKind + ":" + m.HwirElementId)
                    .Distinct(StringComparer.Ordinal).Count() != root.SourceHwirMappings.Count)
                throw new InvalidDataException("C# HLS design index root record is invalid: " + root.RootId);
        }
    }
}
