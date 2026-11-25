namespace CircuitWeave.RoslynSandbox.Linux;

/// <summary>One visible cgroup-v2 mount decoded from procfs mountinfo.</summary>
public sealed record CgroupV2VisibleMount(string Root, string MountPoint);

/// <summary>
/// The visible path mapping for the process's unified cgroup-v2 membership. Procfs alone cannot
/// prove that a mountinfo root of "/" is the host hierarchy root because a cgroup namespace can
/// hide ancestors. Therefore this result never claims complete host-hierarchy coverage.
/// </summary>
public sealed record CgroupV2HierarchyPathResolution(
    bool Resolved,
    string? Error,
    string? MembershipPath,
    CgroupV2VisibleMount? Mount,
    string? VisibleLeafPath,
    IReadOnlyList<string> VisibleAncestorPathsLeafToMountRoot,
    bool ActualHierarchyRootProven,
    string Coverage)
{
    internal static CgroupV2HierarchyPathResolution Refused(string error) => new(
        false, error, null, null, null, Array.Empty<string>(), false, "Unknown");
}

/// <summary>
/// Maps a unified cgroup-v2 membership to exactly one cgroup2 mount and enumerates the visible
/// ancestors from the membership leaf through that mount's root. This is deliberately a path
/// resolver only: it does not read controller files or attest ancestors hidden by namespaces.
/// </summary>
public static class CgroupV2HierarchyPathResolver
{
    /// <summary>Resolves procfs membership and mountinfo text without assuming namespace-root completeness.</summary>
    public static CgroupV2HierarchyPathResolution Resolve(string procCgroup, string procMountInfo)
    {
        ArgumentNullException.ThrowIfNull(procCgroup);
        ArgumentNullException.ThrowIfNull(procMountInfo);

        if (!TryReadUnifiedMembership(procCgroup, out string? membership, out string? membershipError))
            return CgroupV2HierarchyPathResolution.Refused(membershipError!);
        if (!TryReadCgroup2Mounts(procMountInfo, out IReadOnlyList<CgroupV2VisibleMount>? mounts,
                out string? mountError))
            return CgroupV2HierarchyPathResolution.Refused(mountError!);

        CgroupV2VisibleMount[] matches = mounts!
            .Where(m => IsSameOrDescendant(membership!, m.Root))
            .ToArray();
        if (matches.Length == 0)
            return CgroupV2HierarchyPathResolution.Refused("MembershipOutsideVisibleCgroup2Mounts");
        if (matches.Length != 1)
            return CgroupV2HierarchyPathResolution.Refused("AmbiguousCgroup2MountMapping");

        CgroupV2VisibleMount selected = matches[0];
        string relative = selected.Root == "/"
            ? membership == "/" ? string.Empty : membership![1..]
            : membership == selected.Root ? string.Empty : membership![(selected.Root.Length + 1)..];
        string leaf = relative.Length == 0
            ? selected.MountPoint
            : selected.MountPoint == "/" ? "/" + relative : selected.MountPoint + "/" + relative;
        string[] leafParts = PathParts(leaf);
        string[] mountParts = PathParts(selected.MountPoint);
        if (leafParts.Length < mountParts.Length ||
            !leafParts.Take(mountParts.Length).SequenceEqual(mountParts, StringComparer.Ordinal))
            return CgroupV2HierarchyPathResolution.Refused("ResolvedLeafEscapesMountPoint");

        var ancestors = new List<string>();
        for (int length = leafParts.Length; length >= mountParts.Length; length--)
            ancestors.Add(FormatPath(leafParts.Take(length)));

        // mountinfo's root is namespace-relative. Even "/" can be the root of a cgroup namespace,
        // so no value inferable from these two procfs files proves that host ancestors are visible.
        string coverage = selected.Root == "/" ? "UnknownAboveNamespaceMountRoot" : "KnownPartialAboveSubtreeMount";
        return new CgroupV2HierarchyPathResolution(true, null, membership, selected, leaf,
            ancestors.AsReadOnly(), false, coverage);
    }

    private static bool TryReadUnifiedMembership(string text, out string? membership, out string? error)
    {
        membership = null;
        error = null;
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string line in lines)
        {
            string[] fields = line.Split(':');
            if (fields.Length != 3 || fields[0].Length == 0)
            {
                error = "MalformedProcCgroupLine";
                return false;
            }
            if (fields[1].Length != 0) continue;
            if (fields[0] != "0" || membership is not null)
            {
                error = "AmbiguousUnifiedCgroupMembership";
                return false;
            }
            if (!TryNormalizeAbsolutePath(fields[2], out membership))
            {
                error = "MalformedUnifiedCgroupMembershipPath";
                return false;
            }
        }
        if (membership is null)
        {
            error = "UnifiedCgroupMembershipMissing";
            return false;
        }
        return true;
    }

    private static bool TryReadCgroup2Mounts(string text,
        out IReadOnlyList<CgroupV2VisibleMount>? mounts, out string? error)
    {
        var found = new List<CgroupV2VisibleMount>();
        error = null;
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string line in lines)
        {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int separator = Array.IndexOf(fields, "-");
            if (separator < 6 || fields.Length < separator + 4)
            {
                error = "MalformedMountInfoLine";
                mounts = null;
                return false;
            }
            if (!string.Equals(fields[separator + 1], "cgroup2", StringComparison.Ordinal)) continue;
            if (!TryDecodeMountInfoField(fields[3], out string? rootField) ||
                !TryDecodeMountInfoField(fields[4], out string? mountPointField) ||
                !TryNormalizeAbsolutePath(rootField!, out string? root) ||
                !TryNormalizeAbsolutePath(mountPointField!, out string? mountPoint))
            {
                error = "MalformedCgroup2MountPath";
                mounts = null;
                return false;
            }
            found.Add(new CgroupV2VisibleMount(root!, mountPoint!));
        }
        if (found.Count == 0)
        {
            error = "Cgroup2MountMissing";
            mounts = null;
            return false;
        }
        mounts = found.AsReadOnly();
        return true;
    }

    private static bool TryDecodeMountInfoField(string value, out string? decoded)
    {
        decoded = null;
        var result = new System.Text.StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\')
            {
                result.Append(value[i]);
                continue;
            }
            if (i + 3 >= value.Length || value[i + 1] is < '0' or > '7' ||
                value[i + 2] is < '0' or > '7' || value[i + 3] is < '0' or > '7')
                return false;
            int octal = (value[i + 1] - '0') * 64 + (value[i + 2] - '0') * 8 + value[i + 3] - '0';
            if (octal is not (0x20 or 0x09 or 0x0a or 0x5c)) return false;
            result.Append((char)octal);
            i += 3;
        }
        decoded = result.ToString();
        return true;
    }

    private static bool TryNormalizeAbsolutePath(string path, out string? normalized)
    {
        normalized = null;
        if (path.Length == 0 || path[0] != '/' || path.Contains('\0')) return false;
        if (path == "/")
        {
            normalized = "/";
            return true;
        }
        string[] parts = path.Split('/');
        if (parts.Skip(1).Any(part => part.Length == 0 || part is "." or "..")) return false;
        normalized = "/" + string.Join('/', parts.Skip(1));
        return true;
    }

    private static bool IsSameOrDescendant(string path, string root) =>
        root == "/" || path == root || path.StartsWith(root + "/", StringComparison.Ordinal);

    private static string[] PathParts(string path) => path == "/"
        ? [] : path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static string FormatPath(IEnumerable<string> parts)
    {
        string value = string.Join('/', parts);
        return value.Length == 0 ? "/" : "/" + value;
    }
}
