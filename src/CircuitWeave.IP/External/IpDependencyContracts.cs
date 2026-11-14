using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;

namespace CircuitWeave.IP.External;

// EXT08 is a data-only importer, never a file loader, package installer or proof authority.
public sealed record OfflineIpFile(string Path, ReadOnlyMemory<byte> Bytes, string Sha256,
    bool IsLink = false);
public sealed record OfflineFuseSocCore(string Manifest, string Sha256, IReadOnlyList<OfflineIpFile> Files);
public sealed record OfflineFuseSocSnapshot(string RootCore, string Target,
    IReadOnlyDictionary<string, string> Parameters, IReadOnlyList<OfflineFuseSocCore> Cores);
public sealed record OfflineBenderPackage(string Name, string Revision, string Version,
    string SourceUrl, IReadOnlyList<OfflineIpFile> OrderedFiles);

public sealed record ExternalIpOrderedSource(string CoreId, string Path, string Sha256,
    string FileType, bool IsInclude);
public sealed record ExternalIpCorePin(string CoreId, string Revision, string ManifestSha256)
{
    // Bender Git object pin and permitted locator are immutable metadata, NEVER download instructions.
    public string? GitRevision { get; init; }
    public string? SourceUri { get; init; }
}

public sealed record ExternalIpDependencyClosure(string RootCoreId, string LockDigest,
    IReadOnlyList<string> OrderedSourceDigests, IReadOnlyList<string> DependencyDigests,
    IReadOnlyDictionary<string, string> Parameters)
{
    public string Ecosystem { get; init; } = "";
    public string Target { get; init; } = "";
    public string TopModule { get; init; } = "";
    public string ClosureDigest { get; init; } = "";
    public string? LicenseSpdx { get; init; }
    public IReadOnlyList<ExternalIpOrderedSource> OrderedSources { get; init; } =
        Array.Empty<ExternalIpOrderedSource>();
    public IReadOnlyList<ExternalIpCorePin> CorePins { get; init; } =
        Array.Empty<ExternalIpCorePin>();
}

public interface IExternalIpDependencyReader
{
    Task<ExternalIpDependencyClosure> ResolveSnapshotAsync(string LockFileDigest,
        CancellationToken cancellationToken);
}

/// <summary>Compatibility is delegated to the existing fail-closed IP checker with NO evidence.
/// A discovered closure never qualifies hardware or creates a provider lock.</summary>
public static class ExternalIpCompatibilityGate
{
    public static HardwareIpCompatibility CompareUnqualified(ExternalIpDependencyClosure closure,
        HardwareIpCandidate candidate, HwHardwareContract required, HwTargetDescription target)
    {
        ArgumentNullException.ThrowIfNull(closure);
        ArgumentNullException.ThrowIfNull(candidate);
        // Caller-constructed/modified records must fail closed, without throwing
        // LINQ Single exceptions or dereferencing absent lists.
        ExternalIpCorePin[] rootPin = closure.CorePins is { Count: > 0 }
            ? closure.CorePins.Where(p => p is not null && p.CoreId == closure.RootCoreId)
                .Take(2).ToArray()
            : Array.Empty<ExternalIpCorePin>();
        if (rootPin.Length != 1 || closure.OrderedSources is not { Count: > 0 } ||
            closure.OrderedSourceDigests is null ||
            closure.OrderedSources.Count != closure.OrderedSourceDigests.Count ||
            closure.DependencyDigests is null || candidate.Dependencies is null ||
            !OfflineIpGuard.Sha(closure.ClosureDigest) ||
            candidate.Qualification is not null || candidate.Provider != closure.Ecosystem ||
            candidate.CoreId != closure.RootCoreId ||
            candidate.Version != rootPin[0].Revision ||
            candidate.TopModule != closure.TopModule ||
            candidate.SourceDigest != closure.ClosureDigest ||
            candidate.LicenseSpdx != closure.LicenseSpdx ||
            !candidate.Dependencies.SequenceEqual(closure.DependencyDigests))
            throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch,
                "Candidate not bound to exact unqualified source closure.");
        return new FailClosedIpCompatibilityChecker().Compare(required, candidate, target,
            Array.Empty<HwEvidenceReference>());
    }
}

internal static class OfflineIpGuard
{
    internal static IpQualificationException CreateException(string reason) =>
        new(IpDiagnosticCodes.CatalogMismatch, "EXT08: " + reason);
    [DoesNotReturn]
    internal static void Reject(string reason) => throw CreateException(reason);
    internal static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    internal static string Hash(string text) => Hash(Encoding.UTF8.GetBytes(text));
    internal static bool Sha(string? s) => s is { Length: 64 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static bool Version(string? s)
    {
        if (s is null) return false;
        string[] parts = s.Split('.');
        return parts.Length == 3 && parts.All(p => p.Length > 0 &&
            (p.Length == 1 || p[0] != '0') && p.All(char.IsAsciiDigit) && int.TryParse(p, out _));
    }
    internal static bool Token(string? s) => s is { Length: > 0 and <= 128 } &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
    internal static string Revision(string core)
    {
        string[] p = core.Split(':');
        if (p.Length != 4 || !p.Take(3).All(Token) || !Version(p[3]))
            Reject("Only exact CAPI2 vendor:library:name:X.Y.Z core identities.");
        return p[3];
    }
    internal static string Family(string core) => string.Join(":", core.Split(':').Take(3));
    internal static string Path(string p)
    {
        if (p is null || p.Length is < 1 or > 260 || p.StartsWith('/') ||
            p.Contains('\\') || p.Contains(':') || p.Contains('%') || p.Contains('?') ||
            p.Contains('#') || p.Contains("//") ||
            p.Split('/').Any(part => part is "" or "." or ".." ||
                !part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+')))
            Reject("Path escape, remote locator or ambiguous local filename: " + p);
        // Identical spelling on Linux may alias on Windows; refuse device paths
        // and trailing-dot normalization instead of exporting an ambiguous closure.
        foreach (string segment in p.Split('/'))
        {
            if (segment.EndsWith(".", StringComparison.Ordinal))
                Reject("Windows-trimmed path segment: " + p);
            string stem = segment.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
                stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                    stem[3] is >= '1' and <= '9')
                Reject("Windows device-name path segment: " + p);
        }
        return p;
    }
    internal static OfflineIpFile Freeze(OfflineIpFile file)
    {
        if (file is null) Reject("Null source.");
        Path(file.Path);
        if (file.IsLink) Reject("Symlink/reparse-point source denied.");
        if (!Sha(file.Sha256) || file.Bytes.Length is < 1 or > 16777216)
            Reject("Unpinned or oversized owned source.");
        byte[] bytes = file.Bytes.ToArray();
        if (Hash(bytes) != file.Sha256) Reject("Source hash drift: " + file.Path);
        // No implicit include search paths, macro-expanded paths or files outside closure.
        // Full HDL preprocessing belongs to an independently reviewed frontend.
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException)
        { Reject("Non-UTF8 HDL source is unsupported."); throw; }
        if (text.Contains("`include", StringComparison.Ordinal))
            Reject("HDL include directives require a separate bounded preprocessor.");
        return file with { Bytes = bytes };
    }
    internal static string Manifest(string text, string digest)
    {
        if (text is null || !Sha(digest) || Encoding.UTF8.GetByteCount(text) > 1048576 ||
            Hash(text) != digest) Reject("Unpinned/changed/oversized manifest.");
        return text;
    }
    internal static string ClosureHash(string eco, string lockSha, string root, string target,
        IEnumerable<ExternalIpCorePin> pins, IEnumerable<ExternalIpOrderedSource> sources,
        IReadOnlyDictionary<string, string> parameters)
    {
        StringBuilder s = new StringBuilder("CircuitWeave/EXT08/source-closure/v1\n");
        void Add(string x) => s.Append(x.Length).Append(':').Append(x).Append('\n');
        Add(eco); Add(lockSha); Add(root); Add(target);
        foreach (KeyValuePair<string, string> kv in parameters.OrderBy(k => k.Key, StringComparer.Ordinal))
        { Add(kv.Key); Add(kv.Value); }
        foreach (ExternalIpCorePin p in pins) { Add(p.CoreId); Add(p.Revision); Add(p.ManifestSha256); Add(p.GitRevision ?? ""); Add(p.SourceUri ?? ""); }
        foreach (ExternalIpOrderedSource f in sources)
        { Add(f.CoreId); Add(f.Path); Add(f.Sha256); Add(f.FileType); Add(f.IsInclude ? "1" : "0"); }
        return Hash(s.ToString());
    }
}

// Intentional small, fail-closed YAML subset. No anchors, tags, interpolation, inline mappings,
// scripts, shell, multiline scalars, nested sequences or implicit type coercion.
internal static class OfflineYaml
{
    internal abstract record Node;
    internal sealed record Map(Dictionary<string, Node> Data) : Node;
    internal sealed record Seq(IReadOnlyList<string> Data) : Node;
    internal sealed record Value(string Data) : Node;
    private sealed record Line(int Indent, string Body);

    internal static Map Parse(string input, bool capi)
    {
        if (input is null || Encoding.UTF8.GetByteCount(input) > 1048576)
            OfflineIpGuard.Reject("YAML budget.");
        string[] rows = input.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (rows.Length > 8192) OfflineIpGuard.Reject("YAML line budget.");
        if (capi && (rows.Length == 0 || rows[0] != "CAPI=2:"))
            OfflineIpGuard.Reject("Missing exact CAPI=2: header.");
        List<Line> lines = new List<Line>();
        for (int i = capi ? 1 : 0; i < rows.Length; i++)
        {
            string row = rows[i], body = row.Trim();
            if (row.Length > 4096 || row.Contains('\t') || row.Contains('\r') ||
                row.Any(c => c < ' ')) OfflineIpGuard.Reject("YAML control/line.");
            if (body.Length == 0 || body.StartsWith('#')) continue;
            if (body.Contains('&') || body.Contains('*') || body.Contains('!') ||
                body.Contains("<<") || body.Contains('|') || body.Contains('>') ||
                body.Contains('$') || body.Contains((char)96) || body.Contains('{') ||
                body.Contains('}') || body.Contains('[') && body != "[]" &&
                !body.EndsWith(": []", StringComparison.Ordinal))
                OfflineIpGuard.Reject("Unsupported YAML/remote hook construct.");
            int indent = row.Length - row.TrimStart(' ').Length;
            if (indent % 2 != 0) OfflineIpGuard.Reject("YAML indentation.");
            lines.Add(new Line(indent, body));
        }
        int at = 0;
        if (lines.Count == 0 || lines[0].Indent != 0)
            OfflineIpGuard.Reject("Empty/indented document.");
        Map result = ParseMap(lines, ref at, 0);
        if (at != lines.Count) OfflineIpGuard.Reject("Unexpected YAML remainder.");
        return result;
    }
    private static Map ParseMap(List<Line> lines, ref int at, int indent)
    {
        Dictionary<string, Node> entries = new Dictionary<string, Node>(StringComparer.Ordinal);
        while (at < lines.Count && lines[at].Indent == indent &&
            !lines[at].Body.StartsWith("- ", StringComparison.Ordinal))
        {
            string row = lines[at++].Body;
            int split = row.IndexOf(':');
            if (split < 1) OfflineIpGuard.Reject("Malformed mapping.");
            string key = row[..split].Trim(), val = row[(split + 1)..].Trim();
            if (!OfflineIpGuard.Token(key) || !entries.TryAdd(key, new Value("")))
                OfflineIpGuard.Reject("Duplicate/invalid mapping key: " + key);
            if (val.Length != 0)
                entries[key] = val == "[]" ? new Seq(Array.Empty<string>()) : new Value(Decode(val));
            else
            {
                if (at == lines.Count || lines[at].Indent != indent + 2)
                    OfflineIpGuard.Reject("Missing or malformed nested mapping.");
                entries[key] = lines[at].Body.StartsWith("- ", StringComparison.Ordinal)
                    ? ParseSeq(lines, ref at, indent + 2)
                    : ParseMap(lines, ref at, indent + 2);
            }
        }
        return new Map(entries);
    }
    private static Seq ParseSeq(List<Line> lines, ref int at, int indent)
    {
        List<string> entries = new List<string>();
        while (at < lines.Count && lines[at].Indent == indent &&
            lines[at].Body.StartsWith("- ", StringComparison.Ordinal))
        {
            string text = lines[at++].Body[2..].Trim();
            entries.Add(Decode(text));
        }
        return new Seq(entries);
    }
    private static string Decode(string s)
    {
        if (s.Length == 0 || s.Contains(" #") || s.Contains('\\') || s.StartsWith('-') ||
            s.StartsWith('@') || s.Contains('\''))
            OfflineIpGuard.Reject("Ambiguous YAML scalar.");
        if (s.StartsWith('"'))
        {
            try { return System.Text.Json.JsonSerializer.Deserialize<string>(s) ??
                throw new FormatException(); }
            catch (Exception e) when (e is FormatException or System.Text.Json.JsonException)
            { OfflineIpGuard.Reject("Invalid quoted scalar."); }
        }
        if (s.Contains('"')) OfflineIpGuard.Reject("Invalid scalar quotes.");
        return s;
    }
    internal static void Keys(Map map, params string[] keys)
    {
        if (map.Data.Keys.Any(k => !keys.Contains(k, StringComparer.Ordinal)))
            OfflineIpGuard.Reject("Unknown/remote/hook YAML field.");
    }
    internal static Map GetMap(Map parent, string key) =>
        parent.Data.TryGetValue(key, out Node? v) && v is Map m ? m :
        throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch, "Missing map: " + key);
    internal static Seq GetSeq(Map parent, string key) =>
        parent.Data.TryGetValue(key, out Node? v) && v is Seq l ? l :
        throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch, "Missing list: " + key);
    internal static string Get(Map parent, string key) =>
        parent.Data.TryGetValue(key, out Node? v) && v is Value s ? s.Data :
        throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch, "Missing scalar: " + key);
    internal static string? Optional(Map parent, string key) =>
        parent.Data.TryGetValue(key, out Node? v) ? v is Value s ? s.Data :
        throw new IpQualificationException(IpDiagnosticCodes.CatalogMismatch, "Non-scalar: " + key) : null;
}
