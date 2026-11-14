using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.IP;
using CircuitWeave.IP.External;

namespace CircuitWeave.IP.External.ReusableIp;

/// <summary>Bytes are supplied explicitly by an approved caller; no paths are opened.</summary>
public sealed record OfflineIpFile(string Repository, string Path, ReadOnlyMemory<byte> Bytes);
public sealed record OfflineIpFileDigest(string Repository, string Path, string GitBlobSha1,
    string Sha256, long Length, string SpdxExpression);
public sealed record ReusableIpExpectation(string Commit, string Release, string LicenseSpdx,
    IReadOnlyList<ReusableIpPort> Ports, IReadOnlyList<ReusableIpParameter> Parameters,
    ReusableIpTemporalPolicy Temporal);

/// <summary>Validated local file bytes and separately scoped source/dependency
/// bundles; this is an unqualified SOURCE snapshot, never a hardware provider lock.</summary>
public sealed class PulpOfflineSnapshot
{
    private readonly byte[] _source;
    private readonly IReadOnlyList<(string Id, string Version, byte[] Bytes)> _dependencies;

    internal PulpOfflineSnapshot(ReusableIpProfile profile,
        IReadOnlyList<OfflineIpFileDigest> files, byte[] source,
        IReadOnlyList<(string Id, string Version, byte[] Bytes)> dependencies)
    {
        // Import may be driven by an internal fixture whose record properties
        // contain mutable caller-owned arrays; never retain those list objects.
        Profile = profile with
        {
            FileClosure = Array.AsReadOnly(profile.FileClosure.ToArray()),
            Ports = Array.AsReadOnly(profile.Ports.ToArray()),
            Parameters = Array.AsReadOnly(profile.Parameters.ToArray())
        };
        Files = Array.AsReadOnly(files.ToArray());
        _source = (byte[])source.Clone();
        _dependencies = dependencies.Select(d => (d.Id, d.Version, (byte[])d.Bytes.Clone())).ToArray();
        SourceDigest = Sha256(_source);
        DependencyPins = Array.AsReadOnly(_dependencies.Select(d =>
            new IpDependencyPin(d.Id, d.Version, Sha256(d.Bytes))).ToArray());
        Source = new ExternalIpSourceSnapshot(profile.Repository, profile.Commit,
            Array.AsReadOnly(Files.Select(f => f.Sha256).ToArray()), profile.LicenseSpdx,
            profile.TopModule);
    }

    public ReusableIpProfile Profile { get; }
    public ExternalIpSourceSnapshot Source { get; }
    public IReadOnlyList<OfflineIpFileDigest> Files { get; }
    public string SourceDigest { get; }
    public IReadOnlyList<IpDependencyPin> DependencyPins { get; }

    public IpLocalArtifactBundle CopyLocalArtifacts() =>
        new((byte[])_source.Clone(), Array.AsReadOnly(_dependencies.Select(d =>
            new IpDependencyPayload(d.Id, d.Version, (byte[])d.Bytes.Clone())).ToArray()));

    public IpLocalManifest DraftLocalManifest(HwHardwareContract contract, IpTargetPin target,
        IReadOnlyList<HwEvidenceReference> evidencePins)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(evidencePins);
        // Deliberately NOT validated into a qualified candidate. SHL-0.51 is
        // currently refused by the existing cwip.local/v1 license policy.
        return new IpLocalManifest(IpLocalManifestCodec.Schema, "local-manifest",
            Profile.Release.TrimStart('v'), Profile.Id, Profile.TopModule,
            Profile.LicenseSpdx, contract, SourceDigest,
            Array.AsReadOnly(DependencyPins.ToArray()), target,
            Array.AsReadOnly(evidencePins.ToArray()));
    }

    public HardwareResolvedIp AttemptLocalQualification(IpLocalManifest manifest,
        HardwareIpQuery query, IReadOnlyList<HwEvidenceReference> evidence,
        IHardwareIpEvidenceAuthority? authority = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(evidence);
        if (manifest.SchemaVersion != IpLocalManifestCodec.Schema ||
            manifest.Provider != "local-manifest" ||
            manifest.CoreId != Profile.Id || manifest.TopModule != Profile.TopModule ||
            manifest.Version != Profile.Release.TrimStart('v'))
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "External snapshots cannot bypass cwip.local/v1 or change exact provider version/top.");
        if (manifest.LicenseSpdx != Profile.LicenseSpdx)
            throw new IpQualificationException(IpDiagnosticCodes.UnknownLicense,
                "License identity cannot be relabeled to bypass review.");
        if (manifest.SourceDigest != SourceDigest)
            throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                "Source bundle is not the imported pinned snapshot.");
        if (manifest.Dependencies is null || !manifest.Dependencies.SequenceEqual(DependencyPins))
            throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                "Dependency closure/version/hash changed.");
        // Reuse the existing cwip.local/v1 manifest/source/dependency gates,
        // which currently refuse SHL-0.51. Future changes to that license
        // allowlist must NEVER unlock clocked, handshake, CDC or collision IP.
        string json = IpLocalManifestCodec.CanonicalJson(manifest);
        _ = new LocalManifestIpProvider(new[] { json }, authority);
        IpLocalManifestCodec.VerifyArtifacts(manifest, CopyLocalArtifacts());
        if (query.Target is null || query.Requirement is null ||
            manifest.Target != new IpTargetPin(query.Target.Name, query.Target.Family,
                query.Target.Backend, query.Target.Technology ?? "",
                query.Target.ToolchainDigest ?? ""))
            throw new IpQualificationException(IpDiagnosticCodes.UnsupportedTarget,
                "Exact target requirements are not pinned by the manifest.");
        throw new IpQualificationException(IpDiagnosticCodes.UnrepresentableClockEdge,
            "EXT10 snapshots are candidate-only: the shared cwip.local/v1 contract cannot " +
            "qualify FIFO/AXI sequential edges, CDC domains, ready/valid or RAM collisions. " +
            "A future license-policy change or injected evidence authority cannot waive this.");
    }

    internal static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

/// <summary>Closed, bounded offline adapter for three reviewed PULP examples.
/// No network, file I/O, interpreter, EDA process or proof authority.</summary>
public sealed class PulpOfflineSnapshotCatalog : IExternalIpSourceCatalog
{
    private const long MaxSingleFileBytes = 8 * 1024 * 1024;
    private const long MaxTotalBytes = 32 * 1024 * 1024;

    private static bool ExactLowerHex(string? pin, int count) =>
        pin is not null && pin.Length == count &&
        pin.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private readonly SortedDictionary<string, PulpOfflineSnapshot> _snapshots =
        new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public PulpOfflineSnapshot Import(string profileId, IReadOnlyList<OfflineIpFile> localFiles)
        => ImportProfile(PulpReusableIpProfiles.Get(profileId), localFiles);

    // Friend-assembly tests only: an arbitrary fixture profile is never registered
    // through the production import entry point.
    internal PulpOfflineSnapshot ImportProfile(ReusableIpProfile profile,
        IReadOnlyList<OfflineIpFile> localFiles)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(localFiles);
        if (string.IsNullOrWhiteSpace(profile.Id) ||
            string.IsNullOrWhiteSpace(profile.Repository) ||
            string.IsNullOrWhiteSpace(profile.TopModule) ||
            string.IsNullOrWhiteSpace(profile.Commit) || !ExactLowerHex(profile.Commit, 40) ||
            profile.Release is null || !profile.Release.StartsWith('v') ||
            !IpDigest.ExactVersion(profile.Release[1..]) ||
            string.IsNullOrWhiteSpace(profile.LicenseSpdx) ||
            profile.Ports is null || profile.Ports.Count is < 1 or > 256 ||
            profile.Ports.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) ||
                p.Direction is not ("input" or "output") ||
                string.IsNullOrWhiteSpace(p.Width)) ||
            profile.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count()
                != profile.Ports.Count ||
            profile.Parameters is null || profile.Parameters.Count > 64 ||
            profile.Parameters.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) ||
                string.IsNullOrWhiteSpace(p.Value)) ||
            profile.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count()
                != profile.Parameters.Count ||
            profile.Temporal is null ||
            string.IsNullOrWhiteSpace(profile.Temporal.ClockAndReset) ||
            string.IsNullOrWhiteSpace(profile.Temporal.Latency) ||
            string.IsNullOrWhiteSpace(profile.Temporal.Handshake) ||
            string.IsNullOrWhiteSpace(profile.Temporal.ReadWriteCollision) ||
            string.IsNullOrWhiteSpace(profile.Temporal.TargetRestrictions))
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Incomplete or unpinned reusable-IP profile metadata.");
        if (profile.FileClosure is null || profile.FileClosure.Count is < 1 or > 64 ||
            profile.FileClosure.Any(p => p is null ||
                string.IsNullOrWhiteSpace(p.Repository) || string.IsNullOrWhiteSpace(p.Path) ||
                !ExactLowerHex(p.GitBlobSha1, 40) || !ExactLowerHex(p.Sha256, 64)) ||
            profile.FileClosure.Select(p => (p.Repository, p.Path)).Distinct().Count()
                != profile.FileClosure.Count)
            throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                "Profile must pin a bounded unique closure with exact Git and SHA-256 digests.");
        if (localFiles.Count != profile.FileClosure.Count)
            throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                "Exact pinned module/include/LICENSE closure required; missing/extra files refused.");
        Dictionary<(string Repository, string Path), byte[]> indexed = new Dictionary<(string Repository, string Path), byte[]>();
        long total = 0;
        foreach (OfflineIpFile? file in localFiles)
        {
            if (file is null || string.IsNullOrEmpty(file.Repository) ||
                string.IsNullOrEmpty(file.Path) || file.Path.Contains("..", StringComparison.Ordinal) ||
                file.Path.StartsWith('/') || file.Path.Contains('\\') ||
                file.Bytes.Length == 0 || file.Bytes.Length > MaxSingleFileBytes)
                throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                    "Invalid source path, missing bytes or file exceeds 8 MiB.");
            total += file.Bytes.Length;
            if (total > MaxTotalBytes || !indexed.TryAdd((file.Repository, file.Path), file.Bytes.ToArray()))
                throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                    "Duplicate file or total closure exceeds 32 MiB.");
        }

        List<OfflineIpFileDigest> digests = new List<OfflineIpFileDigest>();
        foreach (ReusableIpFilePin pin in profile.FileClosure)
        {
            if (!indexed.TryGetValue((pin.Repository, pin.Path), out byte[]? bytes))
                throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                    "Missing pinned file: " + pin.Repository + "/" + pin.Path);
            byte[] head = Encoding.ASCII.GetBytes("blob " + bytes.Length + "\0");
            byte[] hashed = new byte[head.Length + bytes.Length];
            head.CopyTo(hashed, 0);
            bytes.CopyTo(hashed, head.Length);
            string gitBlob = Convert.ToHexString(SHA1.HashData(hashed)).ToLowerInvariant();
            if (!string.Equals(gitBlob, pin.GitBlobSha1, StringComparison.Ordinal))
                throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                    "Upstream Git blob pin differs: " + pin.Path);
            string sha256 = PulpOfflineSnapshot.Sha256(bytes);
            if (!string.Equals(pin.Sha256, sha256, StringComparison.Ordinal))
                throw new IpQualificationException(IpDiagnosticCodes.SourceMismatch,
                    "Independently pinned SHA-256 differs: " + pin.Path);
            string spdx = pin.Path.EndsWith("assertions.svh", StringComparison.Ordinal)
                ? "Apache-2.0" : "SHL-0.51";
            digests.Add(new OfflineIpFileDigest(pin.Repository, pin.Path,
                gitBlob, sha256, bytes.Length, spdx));
        }

        static byte[] Bundle(string repository, Dictionary<(string Repository, string Path), byte[]> data)
        {
            using MemoryStream stream = new MemoryStream();
            using BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write("cwip.ext10/source-bundle/v1");
            KeyValuePair<(string Repository, string Path), byte[]>[] files = data.Where(x => x.Key.Repository == repository)
                .OrderBy(x => x.Key.Path, StringComparer.Ordinal).ToArray();
            writer.Write(files.Length);
            foreach (KeyValuePair<(string Repository, string Path), byte[]> entry in files)
            {
                writer.Write(entry.Key.Path);
                writer.Write(entry.Value.Length);
                writer.Write(entry.Value);
            }
            writer.Flush();
            return stream.ToArray();
        }

        byte[] source = Bundle(profile.Repository, indexed);
        (string Id, string Version, byte[] Bytes)[] deps = indexed.Keys.Select(x => x.Repository)
            .Where(x => x != profile.Repository).Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .Select(x =>
            {
                if (x != PulpReusableIpProfiles.CommonCells)
                    throw new IpQualificationException(IpDiagnosticCodes.DependencyMismatch,
                        "Unsupported cross-repository dependency.");
                return (Id: "pulp-common-cells", Version: "1.39.0", Bytes: Bundle(x, indexed));
            }).ToArray();
        PulpOfflineSnapshot snapshot = new PulpOfflineSnapshot(profile, digests, source, deps);
        lock (_gate) _snapshots[profile.Id] = snapshot;
        return snapshot;
    }

    public Task<IReadOnlyList<ExternalIpSourceSnapshot>> ListSnapshotsAsync(
        string CatalogId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<ExternalIpSourceSnapshot> result = Array.AsReadOnly(
                _snapshots.Where(k => k.Key == CatalogId || CatalogId == "pulp.reusable-ip")
                    .Select(k => k.Value.Source).ToArray());
            return Task.FromResult(result);
        }
    }

    public static void RequireExactExpectation(PulpOfflineSnapshot snapshot,
        ReusableIpExpectation expected)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(expected);
        ReusableIpProfile p = snapshot.Profile;
        if (expected.Commit != p.Commit || expected.Release != p.Release)
            throw new IpQualificationException(IpDiagnosticCodes.InvalidManifest,
                "Provider commit/tag mismatch.");
        if (expected.LicenseSpdx != p.LicenseSpdx)
            throw new IpQualificationException(IpDiagnosticCodes.UnknownLicense,
                "License mismatch or misleading SPDX override.");
        if (expected.Ports is null || !expected.Ports.SequenceEqual(p.Ports))
            throw new IpQualificationException(IpDiagnosticCodes.PortMismatch,
                "Explicit RTL ports, directions or widths differ from pinned example.");
        if (expected.Parameters is null || !expected.Parameters.SequenceEqual(p.Parameters))
            throw new IpQualificationException(IpDiagnosticCodes.PortMismatch,
                "Width/depth/bypass/type parameters differ from pinned example.");
        if (expected.Temporal is null || expected.Temporal.ClockAndReset != p.Temporal.ClockAndReset)
            throw new IpQualificationException(IpDiagnosticCodes.ResetMismatch,
                "Reset, clock edge or domain requirements differ.");
        if (expected.Temporal.Latency != p.Temporal.Latency ||
            expected.Temporal.Handshake != p.Temporal.Handshake)
            throw new IpQualificationException(IpDiagnosticCodes.TimingMismatch,
                "Latency or handshake contract differs.");
        if (expected.Temporal.ReadWriteCollision != p.Temporal.ReadWriteCollision)
            throw new IpQualificationException(IpDiagnosticCodes.UnrepresentableCollision,
                "Memory collision priority or read-during-write claim differs.");
        if (expected.Temporal.TargetRestrictions != p.Temporal.TargetRestrictions)
            throw new IpQualificationException(IpDiagnosticCodes.UnsupportedTarget,
                "Target technology, CDC constraints or other restrictions differ.");
    }

    public static ReusableIpExpectation ExpectationFor(ReusableIpProfile profile) =>
        new(profile.Commit, profile.Release, profile.LicenseSpdx,
            Array.AsReadOnly(profile.Ports.ToArray()),
            Array.AsReadOnly(profile.Parameters.ToArray()), profile.Temporal);
}
