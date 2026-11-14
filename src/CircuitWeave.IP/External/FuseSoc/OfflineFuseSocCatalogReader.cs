using System.Collections.ObjectModel;
using System.Text;

namespace CircuitWeave.IP.External.FuseSoc;

/// <summary>Data-only offline FuseSoC CAPI2 core/fileset reader. Never calls FuseSoC,
/// Python, Edalize, the network, filesystem or a package installer.</summary>
public sealed class OfflineFuseSocCatalogReader : IExternalIpCatalogReader, IExternalIpDependencyReader
{
    private sealed record Core(string Id, string Revision, string ManifestSha,
        string License, OfflineYaml.Map Document, IReadOnlyDictionary<string, OfflineIpFile> Files);

    private readonly IReadOnlyDictionary<string, Core> _cores;
    private readonly string _root;
    private readonly string _target;
    private readonly IReadOnlyDictionary<string, string> _parameters;
    public string SnapshotDigest { get; }

    public OfflineFuseSocCatalogReader(OfflineFuseSocSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Cores is null || snapshot.Parameters is null ||
            snapshot.Cores.Count is < 1 or > 128 ||
            !OfflineIpGuard.Token(snapshot.Target))
            OfflineIpGuard.Reject("Invalid core count, target or parameter map.");
        _root = snapshot.RootCore;
        _target = snapshot.Target;
        if (snapshot.Parameters.Count > 64)
            OfflineIpGuard.Reject("Unbounded parameter count.");
        SortedDictionary<string, string> frozenParameters = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> item in snapshot.Parameters)
        {
            if (!OfflineIpGuard.Token(item.Key) || !SafeValue(item.Value) ||
                !frozenParameters.TryAdd(item.Key, item.Value))
                OfflineIpGuard.Reject("Duplicate, floating or unsafe parameter.");
        }
        _parameters = new ReadOnlyDictionary<string, string>(frozenParameters);
        Dictionary<string, Core> dict = new Dictionary<string, Core>(StringComparer.Ordinal);
        long totalBytes = 0;
        int files = 0;
        foreach (OfflineFuseSocCore? entry in snapshot.Cores)
        {
            if (entry is null) OfflineIpGuard.Reject("Null core.");
            OfflineIpGuard.Manifest(entry.Manifest, entry.Sha256);
            OfflineYaml.Map yaml = OfflineYaml.Parse(entry.Manifest, capi: true);
            OfflineYaml.Keys(yaml, "name", "description", "license", "filesets", "targets", "parameters");
            RefuseInactiveHooks(yaml);
            string id = OfflineYaml.Get(yaml, "name"), rev = OfflineIpGuard.Revision(id);
            string license = OfflineYaml.Get(yaml, "license");
            if (!IpLicensePolicy.IsAllowed(license))
                OfflineIpGuard.Reject("Unapproved SPDX license: " + license);
            Dictionary<string, OfflineIpFile> owned = new Dictionary<string, OfflineIpFile>(StringComparer.Ordinal);
            HashSet<string> portablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entry.Files is null || entry.Files.Count is < 1 or > 2048)
                OfflineIpGuard.Reject("Missing/unbounded owned files.");
            foreach (OfflineIpFile file in entry.Files)
            {
                OfflineIpFile frozen = OfflineIpGuard.Freeze(file);
                totalBytes += frozen.Bytes.Length;
                files++;
                if (totalBytes > 67108864 || files > 2048 ||
                    !portablePaths.Add(frozen.Path) || !owned.TryAdd(frozen.Path, frozen))
                    OfflineIpGuard.Reject("Duplicate or excessive owned source.");
            }
            if (!dict.TryAdd(id, new Core(id, rev, entry.Sha256, license, yaml,
                new ReadOnlyDictionary<string, OfflineIpFile>(owned))))
                OfflineIpGuard.Reject("Duplicate core identity.");
        }
        if (!dict.ContainsKey(_root) ||
            dict.Keys.GroupBy(OfflineIpGuard.Family, StringComparer.Ordinal)
                .Any(g => g.Count() != 1))
            OfflineIpGuard.Reject("Missing root or conflicting exact core versions.");
        _cores = new ReadOnlyDictionary<string, Core>(dict);
        StringBuilder sb = new StringBuilder("CircuitWeave/EXT08/fusesoc-snapshot/v1\n");
        void Field(string s) => sb.Append(s.Length).Append(':').Append(s).Append('\n');
        Field(_root); Field(_target);
        foreach (KeyValuePair<string, string> p in _parameters) { Field(p.Key); Field(p.Value); }
        foreach (Core? c in dict.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            Field(c.Id); Field(c.ManifestSha);
            foreach (OfflineIpFile? f in c.Files.Values.OrderBy(f => f.Path, StringComparer.Ordinal))
            { Field(f.Path); Field(f.Sha256); }
        }
        SnapshotDigest = OfflineIpGuard.Hash(sb.ToString());
    }

    private static void RefuseInactiveHooks(OfflineYaml.Map manifest)
    {
        OfflineYaml.Map sets = OfflineYaml.GetMap(manifest, "filesets");
        if (sets.Data.Count is < 1 or > 128) OfflineIpGuard.Reject("Fileset budget.");
        foreach ((string _, OfflineYaml.Node? node) in sets.Data)
        {
            OfflineYaml.Map fs = node as OfflineYaml.Map ??
                throw OfflineIpGuard.CreateException("Malformed fileset.");
            OfflineYaml.Keys(fs, "file_type", "files", "depend");
        }
        OfflineYaml.Map targets = OfflineYaml.GetMap(manifest, "targets");
        if (targets.Data.Count is < 1 or > 128) OfflineIpGuard.Reject("Target budget.");
        foreach ((string _, OfflineYaml.Node? node) in targets.Data)
        {
            OfflineYaml.Map t = node as OfflineYaml.Map ??
                throw OfflineIpGuard.CreateException("Malformed target.");
            OfflineYaml.Keys(t, "filesets", "toplevel", "parameters");
        }
        if (manifest.Data.TryGetValue("parameters", out OfflineYaml.Node? defs))
        {
            OfflineYaml.Map parameters = defs as OfflineYaml.Map ??
                throw OfflineIpGuard.CreateException("Invalid parameter declarations.");
            if (parameters.Data.Count > 64)
                OfflineIpGuard.Reject("Invalid parameter declarations.");
            foreach ((string _, OfflineYaml.Node? node) in parameters.Data)
            {
                OfflineYaml.Map def = node as OfflineYaml.Map ??
                    throw OfflineIpGuard.CreateException("Invalid parameter declaration.");
                OfflineYaml.Keys(def, "datatype", "paramtype", "description", "default");
                if (OfflineYaml.Get(def, "datatype") is not ("int" or "str" or "bool") ||
                    OfflineYaml.Get(def, "paramtype") is not ("vlogparam" or "vlogdefine"))
                    OfflineIpGuard.Reject("Unsupported parameter datatype or command-line binding.");
                string? fallback = OfflineYaml.Optional(def, "default");
                if (fallback is not null && !SafeValue(fallback))
                    OfflineIpGuard.Reject("Untrusted parameter default.");
            }
        }
    }

    private static bool SafeValue(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or '+');

    public Task<IReadOnlyList<ExternalCatalogEntry>> ReadAsync(string CatalogSnapshotDigest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckDigest(CatalogSnapshotDigest);
        IReadOnlyList<ExternalCatalogEntry> result = _cores.Values
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Select(c => new ExternalCatalogEntry("fusesoc", c.Id, c.Revision,
                c.ManifestSha, Array.AsReadOnly(c.Files.Values
                    .OrderBy(f => f.Path, StringComparer.Ordinal)
                    .Select(f => f.Sha256).ToArray()), c.License, null))
            .ToArray();
        return Task.FromResult(result);
    }

    private void CheckDigest(string supplied)
    {
        if (supplied != SnapshotDigest)
            OfflineIpGuard.Reject("Snapshot digest mismatch.");
    }

    public Task<ExternalIpDependencyClosure> ResolveSnapshotAsync(string LockFileDigest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckDigest(LockFileDigest);
        HashSet<string> visiting = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> done = new HashSet<string>(StringComparer.Ordinal);
        List<ExternalIpOrderedSource> ordered = new List<ExternalIpOrderedSource>();
        List<ExternalIpCorePin> pins = new List<ExternalIpCorePin>();

        void Visit(string id, string target, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth > 128 || !visiting.Add(id))
                OfflineIpGuard.Reject("Recursive or unbounded core dependency.");
            if (!_cores.TryGetValue(id, out Core? core))
                OfflineIpGuard.Reject("Missing exact offline core: " + id);
            if (done.Contains(id)) { visiting.Remove(id); return; }
            OfflineYaml.Map targets = OfflineYaml.GetMap(core.Document, "targets");
            if (!targets.Data.TryGetValue(target, out OfflineYaml.Node? targetNode))
                OfflineIpGuard.Reject("Unknown exact CAPI target: " + target);
            OfflineYaml.Map active = targetNode as OfflineYaml.Map ??
                throw OfflineIpGuard.CreateException("Unknown exact CAPI target: " + target);
            OfflineYaml.Keys(active, "filesets", "toplevel", "parameters");
            IReadOnlyList<string> selected = OfflineYaml.GetSeq(active, "filesets").Data;
            if (selected.Count is < 1 or > 128 || selected.Distinct(StringComparer.Ordinal).Count() != selected.Count)
                OfflineIpGuard.Reject("Invalid target fileset selection.");
            OfflineYaml.Map filesets = OfflineYaml.GetMap(core.Document, "filesets");
            // CAPI2 dependency defaults can consist entirely of filesets; only the root
            // selected target requires a top. A dependency top is advisory metadata.
            string? toplevel = OfflineYaml.Optional(active, "toplevel");
            if (id == _root ? !OfflineIpGuard.Token(toplevel) :
                toplevel is not null && !OfflineIpGuard.Token(toplevel))
                OfflineIpGuard.Reject("Invalid selected target top module.");
            if (id == _root) CheckParameters(core.Document, active);
            else if (active.Data.ContainsKey("parameters"))
                OfflineIpGuard.Reject("Dependency parameters require explicit separate lock.");
            List<(string Path, string Kind)> selectedFiles = new List<(string Path, string Kind)>();
            List<string> deps = new List<string>();
            foreach (string name in selected)
            {
                if (!OfflineIpGuard.Token(name))
                    OfflineIpGuard.Reject("Unknown fileset: " + name);
                OfflineYaml.Node fsnode = filesets.Data.TryGetValue(name, out OfflineYaml.Node? foundFileset) ? foundFileset :
                    throw OfflineIpGuard.CreateException("Unknown fileset: " + name);
                OfflineYaml.Map fs = fsnode as OfflineYaml.Map ??
                    throw OfflineIpGuard.CreateException("Unknown fileset: " + name);
                OfflineYaml.Keys(fs, "file_type", "files", "depend");
                string kind = OfflineYaml.Get(fs, "file_type");
                if (kind is not ("systemVerilogSource" or "verilogSource"))
                    OfflineIpGuard.Reject("Only explicit Verilog/SystemVerilog source types.");
                foreach (string path in OfflineYaml.GetSeq(fs, "files").Data)
                    selectedFiles.Add((OfflineIpGuard.Path(path), kind));
                if (fs.Data.TryGetValue("depend", out OfflineYaml.Node? depNode))
                {
                    OfflineYaml.Seq depList = depNode as OfflineYaml.Seq ??
                        throw OfflineIpGuard.CreateException("Non-list dependency set.");
                    foreach (string dep in depList.Data)
                    {
                        OfflineIpGuard.Revision(dep);
                        deps.Add(dep);
                    }
                }
            }
            foreach (string? dep in deps.Distinct(StringComparer.Ordinal))
            {
                if (dep == id) OfflineIpGuard.Reject("Self dependency.");
                Visit(dep, "default", depth + 1);
            }
            foreach ((string? path, string? kind) in selectedFiles)
            {
                if (!core.Files.TryGetValue(path, out OfflineIpFile? file))
                    OfflineIpGuard.Reject("Fileset references absent owned bytes: " + path);
                if (ordered.Any(x => x.CoreId == id && x.Path == path))
                    OfflineIpGuard.Reject("Duplicate selected source: " + path);
                ordered.Add(new ExternalIpOrderedSource(id, path, file.Sha256, kind,
                    path.EndsWith(".svh", StringComparison.Ordinal) ||
                    path.EndsWith(".vh", StringComparison.Ordinal)));
            }
            pins.Add(new ExternalIpCorePin(id, core.Revision, core.ManifestSha));
            visiting.Remove(id);
            done.Add(id);
        }
        Visit(_root, _target, 0);
        if (ordered.Count is < 1 or > 2048)
            OfflineIpGuard.Reject("Unbounded/empty ordered closure.");
        ReadOnlyCollection<ExternalIpCorePin> frozenPins = Array.AsReadOnly(pins.ToArray());
        ReadOnlyCollection<ExternalIpOrderedSource> frozenFiles = Array.AsReadOnly(ordered.ToArray());
        ReadOnlyCollection<string> dependencyHashes = Array.AsReadOnly(
            pins.Where(p => p.CoreId != _root).Select(p => p.ManifestSha256).ToArray());
        ExternalIpDependencyClosure closure = new ExternalIpDependencyClosure(_root, SnapshotDigest,
            Array.AsReadOnly(ordered.Select(f => f.Sha256).ToArray()),
            dependencyHashes, _parameters)
        {
            Ecosystem = "fusesoc",
            Target = _target,
            TopModule = OfflineYaml.Get(OfflineYaml.GetMap(
                OfflineYaml.GetMap(_cores[_root].Document, "targets"), _target), "toplevel"),
            LicenseSpdx = _cores[_root].License,
            OrderedSources = frozenFiles,
            CorePins = frozenPins,
            ClosureDigest = OfflineIpGuard.ClosureHash("fusesoc", SnapshotDigest, _root,
                _target, frozenPins, frozenFiles, _parameters)
        };
        return Task.FromResult(closure);
    }

    private void CheckParameters(OfflineYaml.Map core, OfflineYaml.Map target)
    {
        IReadOnlyList<string> declared = target.Data.TryGetValue("parameters", out OfflineYaml.Node? p)
            ? p is OfflineYaml.Seq seq ? seq.Data :
                throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                    "Target parameters must be a list.")
            : Array.Empty<string>();
        Dictionary<string, string> accepted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string spec in declared)
        {
            string[] parts = spec.Split('=', 2);
            if (!OfflineIpGuard.Token(parts[0]) ||
                (parts.Length == 2 && !SafeValue(parts[1])) ||
                !accepted.TryAdd(parts[0], parts.Length == 2 ? parts[1] : ""))
                OfflineIpGuard.Reject("Invalid/floating/duplicate parameter.");
        }
        if (accepted.Count != _parameters.Count)
            OfflineIpGuard.Reject("Exact parameter values required.");
        foreach (KeyValuePair<string, string> spec in accepted)
        {
            if (!_parameters.TryGetValue(spec.Key, out string? val) ||
                spec.Value.Length != 0 && val != spec.Value)
                OfflineIpGuard.Reject("Parameter value drift.");
        }
        if (accepted.Count > 0)
        {
            OfflineYaml.Map definitions = OfflineYaml.GetMap(core, "parameters");
            foreach (string parameterName in accepted.Keys)
            {
                OfflineYaml.Map def = OfflineYaml.GetMap(definitions, parameterName);
                OfflineYaml.Keys(def, "datatype", "paramtype", "description", "default");
                string type = OfflineYaml.Get(def, "datatype");
                string binding = OfflineYaml.Get(def, "paramtype");
                // A data-only import must not plan shell/cmdlinearg/file parameters.
                if (binding is not ("vlogparam" or "vlogdefine") ||
                    type is not ("int" or "str" or "bool"))
                    OfflineIpGuard.Reject("Unsupported parameter type/binding.");
                string value = _parameters[parameterName];
                if (type == "int" &&
                    (!long.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign,
                        System.Globalization.CultureInfo.InvariantCulture, out long number) ||
                     number.ToString(System.Globalization.CultureInfo.InvariantCulture) != value))
                    OfflineIpGuard.Reject("Integer parameter requires canonical signed 64-bit literal.");
                if (type == "bool" && value is not ("true" or "false"))
                    OfflineIpGuard.Reject("Boolean parameter requires true or false.");
            }
        }
    }
}
