using CircuitWeave.RoslynSandbox.Linux;
using System.Security.Cryptography;
using System.Text.Json;

int assertions = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + message);
    assertions++;
    Console.WriteLine("PASS: " + message);
}

CgroupV2HierarchyPathResolution nested = Resolve("0::/tenant/workers/agent\n",
    Mount("/tenant", "/sys/fs/cgroup"));
Check(nested.Resolved && nested.MembershipPath == "/tenant/workers/agent" &&
    nested.VisibleLeafPath == "/sys/fs/cgroup/workers/agent" &&
    nested.VisibleAncestorPathsLeafToMountRoot.SequenceEqual([
        "/sys/fs/cgroup/workers/agent", "/sys/fs/cgroup/workers", "/sys/fs/cgroup"]),
    "nested membership maps to ordered visible ancestor paths");

CgroupV2HierarchyPathResolution escaped = Resolve("0::/tenant/job\n",
    Mount("/", "/sys/fs/cgroup/my\\040group"));
Check(escaped.Resolved && escaped.VisibleLeafPath == "/sys/fs/cgroup/my group/tenant/job" &&
    escaped.Mount?.MountPoint == "/sys/fs/cgroup/my group",
    "mountinfo octal escapes decode before path mapping");

CgroupV2HierarchyPathResolution subtree = Resolve("0::/tenant/department/job\n",
    Mount("/tenant/department", "/run/cgroup/department"));
Check(subtree.Resolved && subtree.VisibleLeafPath == "/run/cgroup/department/job" &&
    subtree.Coverage == "KnownPartialAboveSubtreeMount" && !subtree.ActualHierarchyRootProven,
    "subtree mount resolves while explicitly retaining hidden ancestors");

CgroupV2HierarchyPathResolution namespaceRoot = Resolve("0::/non-systemd\n",
    Mount("/", "/sys/fs/cgroup"));
Check(namespaceRoot.Resolved && !namespaceRoot.ActualHierarchyRootProven &&
    namespaceRoot.Coverage == "UnknownAboveNamespaceMountRoot",
    "mountinfo root slash does not prove the actual hierarchy root");

Refuses("0::/tenant/team/job\n", Mount("/tenant/other", "/sys/fs/cgroup"),
    "membership outside the visible mount root refuses");
Refuses("0::/a\n", Mount("/", "/sys/fs/cgroup") + "\n" + Mount("/", "/alternate"),
    "multiple matching cgroup2 mounts refuse as ambiguous");
Refuses("1:name:/legacy\n", Mount("/", "/sys/fs/cgroup"),
    "missing unified membership refuses");
Refuses("0::relative\n", Mount("/", "/sys/fs/cgroup"),
    "relative membership path refuses");
Refuses("0::/a\n0::/b\n", Mount("/", "/sys/fs/cgroup"),
    "duplicate unified membership refuses");
Refuses("0::/a\nmalformed\n", Mount("/", "/sys/fs/cgroup"),
    "malformed proc cgroup line refuses");
Refuses("0::/a\n", "not mountinfo", "malformed mountinfo refuses");
Refuses("0::/a\n", Mount("/", "/sys/fs/cgroup\\777"),
    "unsupported mountinfo octal escape refuses");

DateTimeOffset now = DateTimeOffset.UtcNow;
CgroupV2HierarchyPathResolution attestedHierarchy = Resolve("0::/tenant/job\n",
    Mount("/", "/sys/fs/cgroup"));
string delegatedRoot = Path.Combine(Path.GetTempPath(), "cw-cgroup-delegated-fixture");
CgroupV2HostBudgetAttestation hostAttestation = new(
    CgroupV2HostBudgetAttestationLoader.Schema, "fixture-host", "cgroup:[12345]", "/",
    "/sys/fs/cgroup", delegatedRoot, true, true, 400_000, 100_000,
    4L * 1024 * 1024 * 1024, 256, now.AddMinutes(-1).ToString("O"), now.AddMinutes(2).ToString("O"));
string attestationPath = Path.Combine(Path.GetTempPath(), "cw-cgroup-attestation-" + Guid.NewGuid().ToString("N") + ".json");
try
{
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(string.Empty,
        string.Empty, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "missing externally pinned host budget attestation refuses before worker launch");

    byte[] attestationBytes = JsonSerializer.SerializeToUtf8Bytes(hostAttestation);
    File.WriteAllBytes(attestationPath, attestationBytes);
    string attestationSha = Convert.ToHexString(SHA256.HashData(attestationBytes)).ToLowerInvariant();
    (CgroupV2HostBudgetAttestation Attestation, string Sha256) loadedAttestation = CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        attestationSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.FromMinutes(1));
    Check(loadedAttestation.Sha256 == attestationSha && loadedAttestation.Attestation.CoversHiddenAncestors &&
        loadedAttestation.Attestation.ExclusiveBudget,
        "fresh externally pinned attestation binds host, namespace, mount, delegated root and exclusive hidden budget");

    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        new string('0', 64), attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "attestation digest mismatch refuses");
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        attestationSha, attestedHierarchy, delegatedRoot, "other-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "attestation host identity mismatch refuses");
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        attestationSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[other]", now, TimeSpan.Zero),
        "attestation cgroup namespace mismatch refuses");
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        attestationSha, attestedHierarchy, delegatedRoot + "/other", "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "attestation delegated root mismatch refuses");

    byte[] incompleteBytes = JsonSerializer.SerializeToUtf8Bytes(hostAttestation with { CoversHiddenAncestors = false });
    File.WriteAllBytes(attestationPath, incompleteBytes);
    string incompleteSha = Convert.ToHexString(SHA256.HashData(incompleteBytes)).ToLowerInvariant();
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        incompleteSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "attestation missing hidden ancestor coverage refuses");

    byte[] expiredBytes = JsonSerializer.SerializeToUtf8Bytes(hostAttestation with
    {
        ObservedUtc = now.AddMinutes(-20).ToString("O"),
        ExpiresUtc = now.AddMinutes(-10).ToString("O")
    });
    File.WriteAllBytes(attestationPath, expiredBytes);
    string expiredSha = Convert.ToHexString(SHA256.HashData(expiredBytes)).ToLowerInvariant();
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        expiredSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "expired host budget attestation refuses");

    byte[] sharedBudgetBytes = JsonSerializer.SerializeToUtf8Bytes(hostAttestation with { ExclusiveBudget = false });
    File.WriteAllBytes(attestationPath, sharedBudgetBytes);
    string sharedBudgetSha = Convert.ToHexString(SHA256.HashData(sharedBudgetBytes)).ToLowerInvariant();
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        sharedBudgetSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.Zero),
        "non-exclusive hidden ancestor budget refuses");

    byte[] shortWindowBytes = JsonSerializer.SerializeToUtf8Bytes(hostAttestation with
    {
        ExpiresUtc = now.AddSeconds(20).ToString("O")
    });
    File.WriteAllBytes(attestationPath, shortWindowBytes);
    string shortWindowSha = Convert.ToHexString(SHA256.HashData(shortWindowBytes)).ToLowerInvariant();
    RefuseAttestation(() => CgroupV2HostBudgetAttestationLoader.LoadPinned(attestationPath,
        shortWindowSha, attestedHierarchy, delegatedRoot, "fixture-host", "cgroup:[12345]", now, TimeSpan.FromMinutes(1)),
        "attestation expiring before request budget refuses");
}
finally
{
    File.Delete(attestationPath);
}

Console.WriteLine($"CGROUP V2 PATH RESOLVER TESTS PASS ({assertions})");
return 0;

CgroupV2HierarchyPathResolution Resolve(string membership, string mounts) =>
    CgroupV2HierarchyPathResolver.Resolve(membership, mounts);

void Refuses(string membership, string mounts, string description)
{
    CgroupV2HierarchyPathResolution result = Resolve(membership, mounts);
    Check(!result.Resolved && !result.ActualHierarchyRootProven && result.Error is not null, description);
}

void RefuseAttestation(Action action, string description)
{
    try { action(); }
    catch (InvalidOperationException error) when (error.Message.StartsWith("CW-ROS-SANDBOX-CGROUP:", StringComparison.Ordinal))
    { Check(true, description); return; }
    throw new InvalidOperationException("FAIL: " + description);
}

static string Mount(string root, string mountPoint) =>
    $"36 25 0:32 {root} {mountPoint} rw,nosuid,nodev,noexec,relatime shared:1 - cgroup2 cgroup rw";
