using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.RoslynSandbox.Linux;

/// <summary>
/// Host-issued limits for cgroup ancestors which are outside the worker's visible cgroup mount.
/// The configured SHA-256 pin must come from trusted host deployment configuration, never from a
/// sandbox request. This attestation is structural input, not a cryptographic host signature.
/// </summary>
public sealed record CgroupV2HostBudgetAttestation(
    string Schema,
    string HostId,
    string CgroupNamespace,
    string MountRoot,
    string MountPoint,
    string DelegatedCgroupRoot,
    bool CoversHiddenAncestors,
    bool ExclusiveBudget,
    long EffectiveCpuQuotaMicros,
    long EffectiveCpuPeriodMicros,
    long EffectiveMemoryMaxBytes,
    int EffectivePidsMax,
    string ObservedUtc,
    string ExpiresUtc);

/// <summary>Loads and validates an externally pinned host budget assertion for hidden ancestors.</summary>
public static class CgroupV2HostBudgetAttestationLoader
{
    /// <summary>Versioned schema identifier for the host budget payload.</summary>
    public const string Schema = "circuitweave.cgroup-v2-host-budget-attestation/v1";
    private static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(1);

    /// <summary>Loads a fresh payload, verifies its external digest pin, and binds it to this host hierarchy.</summary>
    public static (CgroupV2HostBudgetAttestation Attestation, string Sha256) LoadPinned(
        string path, string expectedSha256, CgroupV2HierarchyPathResolution hierarchy,
        string delegatedCgroupRoot, string hostId, string cgroupNamespace, DateTimeOffset now,
        TimeSpan requiredRemainingLifetime)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            string.IsNullOrWhiteSpace(expectedSha256) || !IsSha256(expectedSha256))
            throw Refuse("Pinned host budget attestation path and SHA-256 are required.");
        string canonical = Path.GetFullPath(path);
        FileInfo info = new(canonical);
        if (info.LinkTarget is not null || !info.Exists)
            throw Refuse("Host budget attestation must be a regular non-linked file.");
        for (DirectoryInfo? parent = info.Directory; parent is not null; parent = parent.Parent)
            if (parent.LinkTarget is not null)
                throw Refuse("Host budget attestation has a linked parent directory.");
        byte[] bytes = File.ReadAllBytes(canonical);
        string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(digest, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw Refuse("Host budget attestation digest differs from host-pinned configuration.");

        CgroupV2HostBudgetAttestation? attestation;
        try { attestation = JsonSerializer.Deserialize<CgroupV2HostBudgetAttestation>(bytes); }
        catch (JsonException) { throw Refuse("Host budget attestation JSON is malformed."); }
        if (attestation is null || attestation.Schema != Schema ||
            !string.Equals(attestation.HostId, hostId, StringComparison.Ordinal) ||
            !string.Equals(attestation.CgroupNamespace, cgroupNamespace, StringComparison.Ordinal) ||
            !string.Equals(attestation.MountRoot, hierarchy.Mount?.Root, StringComparison.Ordinal) ||
            !string.Equals(attestation.MountPoint, hierarchy.Mount?.MountPoint, StringComparison.Ordinal) ||
            !string.Equals(Path.GetFullPath(attestation.DelegatedCgroupRoot), Path.GetFullPath(delegatedCgroupRoot), StringComparison.Ordinal) ||
            !attestation.CoversHiddenAncestors || !attestation.ExclusiveBudget ||
            attestation.EffectiveCpuQuotaMicros < 1_000 || attestation.EffectiveCpuPeriodMicros is < 1_000 or > 1_000_000 ||
            attestation.EffectiveMemoryMaxBytes < 1 || attestation.EffectivePidsMax < 1)
            throw Refuse("Host budget attestation does not bind this host, cgroup namespace, mount, delegated root, or finite ancestor budget.");

        if (!DateTimeOffset.TryParse(attestation.ObservedUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset observed) ||
            !DateTimeOffset.TryParse(attestation.ExpiresUtc, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset expires) ||
            observed > now || expires < now + requiredRemainingLifetime ||
            expires <= now || expires - observed > MaximumLifetime)
            throw Refuse("Host budget attestation is expired, future-dated, or outside the maximum freshness window.");

        return (attestation, digest);
    }

    /// <summary>Reads the current process cgroup namespace inode identity from procfs.</summary>
    public static string ReadCgroupNamespace()
    {
        try
        {
            FileInfo link = new("/proc/self/ns/cgroup");
            return link.LinkTarget ?? throw Refuse("Cannot identify the current cgroup namespace.");
        }
        catch (IOException) { throw Refuse("Cannot read the current cgroup namespace identity."); }
    }

    private static InvalidOperationException Refuse(string message) =>
        new("CW-ROS-SANDBOX-CGROUP: " + message);

    private static bool IsSha256(string value) => value.Length == 64 &&
        value.All(character => char.IsAsciiHexDigit(character));
}
