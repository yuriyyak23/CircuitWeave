using System.Collections.ObjectModel;
using System.Text;

namespace CircuitWeave.IP.External.Bender;

/// <summary>Imports an already resolved Bender.lock and separately supplied, pinned local
/// package bytes. A lock has no HDL filelist: the filelist is explicit, never synthesized.
/// Git URL is identity metadata only; checkout, fetching and scripts are forbidden.</summary>
public sealed class OfflineBenderLockReader : IExternalIpDependencyReader
{
    private sealed record Package(string Name, string Revision, string Version,
        string Source, string License, IReadOnlyList<string> Dependencies,
        IReadOnlyList<OfflineIpFile> Files, string ContentPin);
    private readonly IReadOnlyDictionary<string, Package> _packages;
    private readonly string _root, _target, _top;
    private readonly string _lockDigest;
    public string LockDigest => _lockDigest;

    public OfflineBenderLockReader(string lockText, string expectedLockSha256,
        string rootPackage, string target, string topModule,
        IReadOnlyList<OfflineBenderPackage> ownedPackages,
        IReadOnlyDictionary<string, string> packageSpdx)
    {
        OfflineIpGuard.Manifest(lockText, expectedLockSha256);
        if (!OfflineIpGuard.Token(rootPackage) || !OfflineIpGuard.Token(target) ||
            !OfflineIpGuard.Token(topModule) ||
            ownedPackages is null || ownedPackages.Count is < 1 or > 128 ||
            packageSpdx is null)
            OfflineIpGuard.Reject("Bender root/target/top/owned packages missing.");
        _root = rootPackage; _target = target; _top = topModule;
        _lockDigest = expectedLockSha256;
        OfflineYaml.Map yaml = OfflineYaml.Parse(lockText, capi: false);
        OfflineYaml.Keys(yaml, "packages");
        OfflineYaml.Map entries = OfflineYaml.GetMap(yaml, "packages");
        if (entries.Data.Count is < 1 or > 128 ||
            entries.Data.Count != ownedPackages.Count ||
            packageSpdx.Count != entries.Data.Count)
            OfflineIpGuard.Reject("Bender lock lacks exact supplied package set.");
        Dictionary<string, OfflineBenderPackage> supplied = new Dictionary<string, OfflineBenderPackage>(StringComparer.Ordinal);
        foreach (OfflineBenderPackage? p in ownedPackages)
            if (p is null || !OfflineIpGuard.Token(p.Name) ||
                !supplied.TryAdd(p.Name, p))
                OfflineIpGuard.Reject("Duplicate/invalid owned package.");
        Dictionary<string, Package> parsed = new Dictionary<string, Package>(StringComparer.Ordinal);
        long total = 0;
        int count = 0;
        foreach ((string? name, OfflineYaml.Node? node) in entries.Data)
        {
            if (!OfflineIpGuard.Token(name))
                OfflineIpGuard.Reject("Unpinned package, unknown license or malformed entry.");
            OfflineYaml.Map lockPackage = node as OfflineYaml.Map ??
                throw OfflineIpGuard.CreateException("Unpinned package, unknown license or malformed entry.");
            OfflineBenderPackage pinned = supplied.TryGetValue(name, out OfflineBenderPackage? suppliedPackage) ? suppliedPackage :
                throw OfflineIpGuard.CreateException("Unpinned package, unknown license or malformed entry.");
            string license = packageSpdx.TryGetValue(name, out string? suppliedLicense) ? suppliedLicense :
                throw OfflineIpGuard.CreateException("Unpinned package, unknown license or malformed entry.");
            if (!IpLicensePolicy.IsAllowed(license))
                OfflineIpGuard.Reject("Unpinned package, unknown license or malformed entry.");
            OfflineYaml.Keys(lockPackage, "revision", "version", "source", "dependencies");
            string revision = OfflineYaml.Get(lockPackage, "revision");
            string version = OfflineYaml.Get(lockPackage, "version");
            if (revision.Length != 40 || !revision.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
                !OfflineIpGuard.Version(version) ||
                pinned.Revision != revision || pinned.Version != version)
                OfflineIpGuard.Reject("Floating, conflicting or mismatched Bender version/revision.");
            OfflineYaml.Map sourceMap = OfflineYaml.GetMap(lockPackage, "source");
            OfflineYaml.Keys(sourceMap, "Git");
            string source = OfflineYaml.Get(sourceMap, "Git");
            if (!SafeGitUrl(source) || pinned.SourceUrl != source)
                OfflineIpGuard.Reject("Unknown/unapproved remote URL: " + source);
            IReadOnlyList<string> dependencies = OfflineYaml.GetSeq(lockPackage, "dependencies").Data;
            if (dependencies.Count > 128 || dependencies.Any(x => !OfflineIpGuard.Token(x)) ||
                dependencies.Distinct(StringComparer.Ordinal).Count() != dependencies.Count)
                OfflineIpGuard.Reject("Invalid Bender dependency list.");
            if (pinned.OrderedFiles is null || pinned.OrderedFiles.Count is < 1 or > 2048)
                OfflineIpGuard.Reject("Missing offline package source filelist.");
            List<OfflineIpFile> files = new List<OfflineIpFile>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (OfflineIpFile sourceFile in pinned.OrderedFiles)
            {
                OfflineIpFile file = OfflineIpGuard.Freeze(sourceFile);
                if (!paths.Add(file.Path) || !SourceType(file.Path, out _))
                    OfflineIpGuard.Reject("Duplicate/unsupported Bender source file.");
                total += file.Bytes.Length;
                if (++count > 2048 || total > 67108864)
                    OfflineIpGuard.Reject("Owned source budget exceeded.");
                files.Add(file);
            }
            StringBuilder digest = new StringBuilder("CircuitWeave/EXT08/bender-package/v1\n");
            digest.Append(name).Append('\n').Append(revision).Append('\n')
                .Append(version).Append('\n').Append(source).Append('\n').Append(license).Append('\n');
            foreach (OfflineIpFile file in files)
                digest.Append(file.Path).Append('\n').Append(file.Sha256).Append('\n');
            string pin = OfflineIpGuard.Hash(digest.ToString());
            parsed.Add(name, new Package(name, revision, version, source, license,
                Array.AsReadOnly(dependencies.ToArray()), Array.AsReadOnly(files.ToArray()), pin));
        }
        if (parsed.Values.GroupBy(p => p.Source, StringComparer.OrdinalIgnoreCase)
            .Any(g => g.Select(p => p.Revision).Distinct(StringComparer.Ordinal).Skip(1).Any()))
            OfflineIpGuard.Reject("Same Git repository mapped to conflicting revisions.");
        if (!parsed.ContainsKey(_root))
            OfflineIpGuard.Reject("Root package absent from lock.");
        _packages = new ReadOnlyDictionary<string, Package>(parsed);
    }

    private static bool SafeGitUrl(string source)
    {
        if (source is null || source.Length > 256 ||
            !Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host != "github.com" || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 ||
            uri.Fragment.Length != 0 || source.Contains('%') || source.Contains('\\') ||
            !source.StartsWith("https://github.com/", StringComparison.Ordinal) ||
            !source.EndsWith(".git", StringComparison.Ordinal))
            return false;
        string rawPath = source["https://github.com/".Length..];
        if (rawPath.Contains("//", StringComparison.Ordinal) ||
            rawPath.Split('/').Any(x => x is "." or "..") ||
            !string.Equals(uri.AbsoluteUri, source, StringComparison.Ordinal))
            return false;
        string[] path = uri.AbsolutePath.Trim('/').Split('/');
        return path.Length == 2 && path.All(x =>
            x.Length > 0 && x.Length <= 128 &&
            x.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'));
    }

    private static bool SourceType(string path, out string kind)
    {
        kind = path.EndsWith(".sv", StringComparison.Ordinal) ||
            path.EndsWith(".svh", StringComparison.Ordinal)
            ? "systemVerilogSource" : "verilogSource";
        return path.EndsWith(".sv", StringComparison.Ordinal) ||
            path.EndsWith(".svh", StringComparison.Ordinal) ||
            path.EndsWith(".v", StringComparison.Ordinal) ||
            path.EndsWith(".vh", StringComparison.Ordinal);
    }

    public Task<ExternalIpDependencyClosure> ResolveSnapshotAsync(string LockFileDigest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (LockFileDigest != _lockDigest)
            OfflineIpGuard.Reject("Lock SHA-256 mismatch.");
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> finished = new HashSet<string>(StringComparer.Ordinal);
        List<ExternalIpOrderedSource> sources = new List<ExternalIpOrderedSource>();
        List<ExternalIpCorePin> pins = new List<ExternalIpCorePin>();
        void Visit(string id, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth > 128 || !active.Add(id))
                OfflineIpGuard.Reject("Recursive/unbounded Bender dependency.");
            if (!_packages.TryGetValue(id, out Package? pkg))
                OfflineIpGuard.Reject("Missing exact local Bender dependency: " + id);
            if (finished.Contains(id)) { active.Remove(id); return; }
            foreach (string dep in pkg.Dependencies) Visit(dep, depth + 1);
            foreach (OfflineIpFile f in pkg.Files)
            {
                SourceType(f.Path, out string? kind);
                sources.Add(new ExternalIpOrderedSource(id, f.Path, f.Sha256,
                    kind, f.Path.EndsWith(".svh", StringComparison.Ordinal) ||
                    f.Path.EndsWith(".vh", StringComparison.Ordinal)));
            }
            pins.Add(new ExternalIpCorePin(id, pkg.Version, pkg.ContentPin)
            { GitRevision = pkg.Revision, SourceUri = pkg.Source });
            finished.Add(id);
            active.Remove(id);
        }
        Visit(_root, 0);
        if (sources.Count is < 1 or > 2048)
            OfflineIpGuard.Reject("Empty/unbounded Bender source closure.");
        ReadOnlyCollection<ExternalIpCorePin> pinned = Array.AsReadOnly(pins.ToArray());
        ReadOnlyCollection<ExternalIpOrderedSource> ordered = Array.AsReadOnly(sources.ToArray());
        ReadOnlyCollection<string> deps = Array.AsReadOnly(pins.Where(p => p.CoreId != _root)
            .Select(p => p.ManifestSha256).ToArray());
        ReadOnlyDictionary<string, string> parameters = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal));
        ExternalIpDependencyClosure result = new ExternalIpDependencyClosure(_root, _lockDigest,
            Array.AsReadOnly(sources.Select(f => f.Sha256).ToArray()), deps, parameters)
        {
            Ecosystem = "bender", Target = _target, TopModule = _top, LicenseSpdx = _packages[_root].License,
            OrderedSources = ordered, CorePins = pinned,
            ClosureDigest = OfflineIpGuard.ClosureHash("bender", _lockDigest, _root,
                _target + ":" + _top, pinned, ordered, parameters)
        };
        return Task.FromResult(result);
    }
}
