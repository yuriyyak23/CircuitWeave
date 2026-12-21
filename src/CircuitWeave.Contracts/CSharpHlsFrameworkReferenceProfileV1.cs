using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Contracts;

/// <summary>
/// Exact SDK/NuGet evidence for the bounded implicit NETStandard.Library 2.0.3 reference closure.
/// This is independent from analyzer NuGet build-effect profiles.
/// </summary>
public sealed record CSharpHlsFrameworkReferenceProfileV1(
    string Schema,
    string FrameworkIdentifier,
    string PackageId,
    string PackageVersion,
    string PackageArchiveSha256,
    string PackageArchiveSha512,
    string PackageContentHash,
    string AssetsSha256,
    string TargetsSha256,
    string ReferenceClosureSha256,
    int ReferenceCount,
    long ReferenceBytes);

public static class CSharpHlsFrameworkReferenceProfileCodecV1
{
    public const string Schema = "circuitweave.csharp-hls-framework-reference-profile/v1";
    public const string FrameworkIdentifier = ".NETStandard";
    public const string PackageId = "NETStandard.Library";
    public const string PackageVersion = "2.0.3";
    public const string PackageArchiveSha256 = "3eb87644f79bcffb3c0331dbdac3c7837265f2cdf58a7bfd93e431776f77c9ba";
    public const string PackageArchiveSha512 = "e78f0cea69c14895b1b089644077dbce8631a626055d96522f4d29e061d8bfc3e48aa1419e74faf265b998612c03f721f5f0cef4690f824150a5689764dee601";
    public const string PackageContentHash = "st47PosZSHrjECdjeIzZQbzivYBJFv6P2nv4cj2ypdI204DO+vZ7l5raGMiX4eXMJ53RfOIg+/s4DHVZ54Nu2A==";
    public const string TargetsSha256 = "7a23f0ce3bed999c432e9f786855795dfba6533b4fb33bdaf387f32215f2060d";
    public const string ReferenceClosureSha256 = "d2da572aad845443c131ec98f479c78d672531e7f6d6c3704dfe93838a8c39f2";
    public const int ReferenceCount = 113;
    public const long ReferenceBytes = 3_803_656;
    public const string ReferencePrefix = "refs/netstandard2.0/";
    private const string ClosureDomain = "CircuitWeave/csharp-hls-framework-reference-closure/v1\n";

    public static CSharpHlsFrameworkReferenceProfileV1 Create(string assetsSha256) => new(
        Schema, FrameworkIdentifier, PackageId, PackageVersion, PackageArchiveSha256,
        PackageArchiveSha512, PackageContentHash, assetsSha256, TargetsSha256,
        ReferenceClosureSha256, ReferenceCount, ReferenceBytes);

    public static string ComputeReferenceClosureSha256(IEnumerable<(string Path, string Sha256)> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        (string Path, string Sha256)[] ordered = references.OrderBy(reference => reference.Path, StringComparer.Ordinal).ToArray();
        StringBuilder canonical = new(ClosureDomain);
        foreach ((string path, string sha256) in ordered)
        {
            canonical.Append(path).Append('\n')
                .Append(sha256.ToLowerInvariant()).Append('\n');
        }
        return Sha256(Encoding.UTF8.GetBytes(canonical.ToString()));
    }

    public static void Validate(CSharpHlsFrameworkReferenceProfileV1? profile, string targetFramework,
        IEnumerable<(string Path, string Sha256)> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        if (targetFramework != "netstandard2.0")
        {
            if (profile is not null)
                throw new InvalidDataException("Framework-reference profile is valid only for a netstandard2.0 project node.");
            return;
        }
        if (profile is null || profile.Schema != Schema || profile.FrameworkIdentifier != FrameworkIdentifier ||
            profile.PackageId != PackageId || profile.PackageVersion != PackageVersion ||
            profile.PackageArchiveSha256 != PackageArchiveSha256 || profile.PackageArchiveSha512 != PackageArchiveSha512 ||
            profile.PackageContentHash != PackageContentHash || profile.TargetsSha256 != TargetsSha256 ||
            profile.ReferenceClosureSha256 != ReferenceClosureSha256 ||
            profile.ReferenceCount != ReferenceCount || profile.ReferenceBytes != ReferenceBytes ||
            !LowerSha256(profile.AssetsSha256))
            throw new InvalidDataException("Framework-reference profile does not match the exact NETStandard.Library 2.0.3 closure.");

        (string Path, string Sha256)[] closure = references
            .Where(reference => reference.Path.StartsWith(ReferencePrefix, StringComparison.Ordinal))
            .OrderBy(reference => reference.Path, StringComparer.Ordinal).ToArray();
        if (closure.Length != ReferenceCount || closure.Any(reference =>
                reference.Path.Length <= ReferencePrefix.Length || !reference.Path.EndsWith(".dll", StringComparison.Ordinal) ||
                !LowerSha256(reference.Sha256)) ||
            ComputeReferenceClosureSha256(closure) != ReferenceClosureSha256)
            throw new InvalidDataException("Selected ReferencePath identities differ from the pinned netstandard2.0 closure.");
    }

    public static bool LowerSha256(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
