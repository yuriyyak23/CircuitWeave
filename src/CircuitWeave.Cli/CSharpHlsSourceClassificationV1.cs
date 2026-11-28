using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsSourceClassificationFileV1(string Path, string SourceSha256,
    string Disposition, IReadOnlyList<string> RootIds, string Reason);

public sealed record CSharpHlsSourceClassificationV1(string Schema, string SnapshotSha256,
    string CompanionSha256, IReadOnlyList<CSharpHlsSourceClassificationFileV1> Files);

/// <summary>Bounded, deterministic classification of every explicit C# source input.</summary>
public static class CSharpHlsSourceClassificationCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-source-classification/v1";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
        MaxDepth = 8
    };

    public static byte[] Serialize(CSharpHlsSourceClassificationV1 value)
    {
        Validate(value);
        CSharpHlsSourceClassificationV1 canonical = value with
        {
            Files = value.Files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => f with
            {
                RootIds = f.RootIds.Order(StringComparer.Ordinal).ToArray()
            }).ToArray()
        };
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(canonical, Options);
        if (bytes.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS source classification exceeds 2 MiB.");
        return bytes;
    }

    public static CSharpHlsSourceClassificationV1 Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > 2 * 1024 * 1024)
            throw new InvalidDataException("C# HLS source classification exceeds 2 MiB.");
        CSharpHlsSourceClassificationV1 value = JsonSerializer.Deserialize<CSharpHlsSourceClassificationV1>(bytes, Options)
            ?? throw new InvalidDataException("Empty C# HLS source classification.");
        Validate(value);
        if (!bytes.SequenceEqual(Serialize(value)))
            throw new InvalidDataException("C# HLS source classification is not canonical.");
        return value;
    }

    private static void Validate(CSharpHlsSourceClassificationV1 value)
    {
        static bool Digest(string? text) => text is { Length: 64 } && text.All(Uri.IsHexDigit);
        static bool SafePath(string? path) => !string.IsNullOrWhiteSpace(path) && !path.StartsWith('/') &&
            !path.Contains('\\') && !path.Contains(':') && path.Split('/').All(p => p is not ("" or "." or ".."));
        static bool SafeId(string? text) => text is { Length: > 0 and <= 128 } &&
            !text.Any(char.IsControl);
        if (value.Schema != Schema || !Digest(value.SnapshotSha256) || !Digest(value.CompanionSha256) ||
            value.Files is null || value.Files.Count is < 1 or > 2048 || value.Files.Any(f => f is null) ||
            value.Files.Select(f => f.Path).Distinct(StringComparer.Ordinal).Count() != value.Files.Count)
            throw new InvalidDataException("C# HLS source classification identity or file bound is invalid.");
        foreach (CSharpHlsSourceClassificationFileV1 file in value.Files)
        {
            if (!SafePath(file.Path) || !Digest(file.SourceSha256) ||
                file.Disposition is not ("HardwareRootSource" or "DependencyOnly" or "UnreferencedSource") ||
                file.RootIds is null || file.RootIds.Count > 61 || file.RootIds.Any(id => !SafeId(id)) ||
                file.RootIds.Distinct(StringComparer.Ordinal).Count() != file.RootIds.Count ||
                file.Disposition == "HardwareRootSource" && file.RootIds.Count == 0 ||
                file.Disposition == "DependencyOnly" && file.RootIds.Count == 0 ||
                file.Disposition == "UnreferencedSource" && file.RootIds.Count != 0 ||
                string.IsNullOrWhiteSpace(file.Reason) || file.Reason.Length > 512)
                throw new InvalidDataException("C# HLS source classification row is invalid: " + file.Path);
        }
    }
}
