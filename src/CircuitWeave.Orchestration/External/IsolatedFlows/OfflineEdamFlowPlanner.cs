// SPDX-License-Identifier: GPL-3.0-only
// EXT11 is a data-only admission boundary. No file, process, network or Python execution.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Orchestration.External.IsolatedFlows;

/// <summary>Asserted artifact identity, NOT an independently measured installed executable.</summary>
public sealed record EdamArtifactPin(string Id, string Version, string Sha256);
public sealed record EdamFilePin(string Path, string Sha256);
public sealed record EdamDependencyPin(string Id, string Sha256);

/// <summary>
/// Offline content-lock assertions supplied by a trusted caller. File/package bytes are
/// NOT read or authenticated by this data-only planner. Exact digest verification of
/// those bytes is a mandatory future runner responsibility.
/// </summary>
public sealed record EdamReadOnlyLock(
    string FlowId,
    string EdamSha256,
    IReadOnlyList<EdamFilePin> Files,
    IReadOnlyList<EdamDependencyPin> Dependencies,
    EdamArtifactPin FuseSoc,
    EdamArtifactPin Edalize);

public sealed record EdamSourceFile(string Path, string FileType, string Sha256);

/// <summary>An immutable, unqualified interpretation of a deliberately small EDAM subset.</summary>
public sealed record EdamReadOnlySnapshot(
    ExternalEdaFlowPlan FlowPlan,
    string EdamName,
    string TopLevel,
    IReadOnlyList<EdamSourceFile> Sources,
    IReadOnlyList<EdamDependencyPin> Dependencies,
    EdamArtifactPin FuseSoc,
    EdamArtifactPin Edalize,
    string LockDigest);

public static class Ext11RefusalCodes
{
    public const string InvalidEdam = "CW-EXT11-EDAM";
    public const string UnsupportedRisk = "CW-EXT11-UNSAFE";
    public const string UnsafePath = "CW-EXT11-PATH";
    public const string MissingLock = "CW-EXT11-LOCK";
    public const string Limit = "CW-EXT11-LIMIT";
    public const string NoSandbox = "CW-EXT11-NO-SANDBOX";
}

public sealed class EdamPlanRefusalException(string code, string explanation)
    : InvalidOperationException(code + ": " + explanation)
{
    public string Code { get; } = code;
}

/// <summary>
/// Parse only a bounded, explicit Edalize EDAM JSON filelist (name, single-item
/// toplevel ARRAY, files with name/file_type). Any backend/tool options, hooks, commands, scripts, parameters,
/// downloads, extension properties or unknown fields are refused, not ignored.
/// Does no filesystem I/O and NEVER invokes FuseSoC, Edalize or the ToolBridge.
/// </summary>
public sealed class OfflineEdamFlowPlanner : IExternalEdaFlowPlanner
{
    private const int MaxEdamBytes = 65_536;
    private const int MaxSources = 128;
    private const int MaxDependencies = 128;
    private readonly string _edamDigest;
    private readonly EdamReadOnlySnapshot _snapshot;

    public OfflineEdamFlowPlanner(byte[] edamUtf8, EdamReadOnlyLock contentLock)
    {
        ArgumentNullException.ThrowIfNull(edamUtf8);
        ArgumentNullException.ThrowIfNull(contentLock);
        if (edamUtf8.Length is 0 or > MaxEdamBytes)
            throw Refuse(Ext11RefusalCodes.Limit, "EDAM byte length outside 1..65536.");
        // Capture an immutable byte snapshot before any parsing.
        byte[] snapshotBytes = (byte[])edamUtf8.Clone();
        _edamDigest = Hash(snapshotBytes);
        if (!IsSha256(contentLock.EdamSha256) ||
            !string.Equals(contentLock.EdamSha256, _edamDigest, StringComparison.Ordinal))
            throw Refuse(Ext11RefusalCodes.MissingLock, "EDAM bytes do not match exact pinned SHA-256.");
        if (!SafeIdentifier(contentLock.FlowId, 128))
            throw Refuse(Ext11RefusalCodes.MissingLock, "Unsafe flow ID.");
        CheckProvider(contentLock.FuseSoc, "fusesoc");
        CheckProvider(contentLock.Edalize, "edalize");

        if (contentLock.Files is null || contentLock.Files.Count is 0 or > MaxSources ||
            contentLock.Dependencies is null || contentLock.Dependencies.Count > MaxDependencies)
            throw Refuse(Ext11RefusalCodes.Limit, "File/dependency closure is missing or oversized.");

        SortedDictionary<string, EdamFilePin> pinnedFiles = new SortedDictionary<string, EdamFilePin>(StringComparer.Ordinal);
        HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (EdamFilePin? pin in contentLock.Files)
        {
            if (pin is null || !SafePath(pin.Path) || !IsSha256(pin.Sha256))
                throw Refuse(Ext11RefusalCodes.UnsafePath, "Invalid relative path or content pin.");
            if (!seenPaths.Add(pin.Path))
                throw Refuse(Ext11RefusalCodes.MissingLock, "Duplicate or case-aliased file pin.");
            pinnedFiles.Add(pin.Path, pin);
        }

        SortedDictionary<string, EdamDependencyPin> deps = new SortedDictionary<string, EdamDependencyPin>(StringComparer.Ordinal);
        HashSet<string> seenDeps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (EdamDependencyPin? dep in contentLock.Dependencies)
        {
            if (dep is null || !SafeIdentifier(dep.Id, 128) || !IsSha256(dep.Sha256))
                throw Refuse(Ext11RefusalCodes.MissingLock, "Invalid dependency identity.");
            if (!seenDeps.Add(dep.Id))
                throw Refuse(Ext11RefusalCodes.MissingLock, "Duplicate or case-aliased dependency.");
            deps.Add(dep.Id, dep);
        }

        string edamName;
        string topLevel;
        SortedDictionary<string, EdamSourceFile> sources = new SortedDictionary<string, EdamSourceFile>(StringComparer.Ordinal);
        HashSet<string> seenSourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(snapshotBytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
            JsonElement root = doc.RootElement;
            StrictKeys(root, ["name", "toplevel", "files"]);
            edamName = StringField(root, "name");
            // Per Edalize EDAM API, toplevel is a list of strings (not a string).
            // This narrow scoped planner accepts exactly one design top.
            topLevel = SingleTopLevel(root);
            if (!SafeIdentifier(edamName, 128))
                throw Refuse(Ext11RefusalCodes.InvalidEdam, "Unsafe EDAM name.");
            JsonElement files = root.GetProperty("files");
            if (files.ValueKind != JsonValueKind.Array ||
                files.GetArrayLength() is 0 or > MaxSources)
                throw Refuse(Ext11RefusalCodes.Limit, "EDAM must contain 1..128 files.");
            foreach (JsonElement file in files.EnumerateArray())
            {
                StrictKeys(file, ["name", "file_type"]);
                string path = StringField(file, "name");
                string type = StringField(file, "file_type");
                if (!SafePath(path))
                    throw Refuse(Ext11RefusalCodes.UnsafePath, "Noncanonical EDAM source path.");
                if (!SafeFileTypeAndExtension(path, type))
                    throw Refuse(Ext11RefusalCodes.UnsupportedRisk,
                        "Unsupported HDL type or inconsistent source file extension.");
                if (!seenSourcePaths.Add(path))
                    throw Refuse(Ext11RefusalCodes.InvalidEdam, "Duplicate or case-aliased EDAM file.");
                if (!pinnedFiles.TryGetValue(path, out EdamFilePin? pin))
                    throw Refuse(Ext11RefusalCodes.MissingLock, "Unpinned EDAM file.");
                sources.Add(path, new EdamSourceFile(path, type, pin.Sha256));
            }
        }
        catch (JsonException)
        {
            throw Refuse(Ext11RefusalCodes.InvalidEdam, "Malformed or over-deep EDAM JSON.");
        }

        if (sources.Count != pinnedFiles.Count)
            throw Refuse(Ext11RefusalCodes.MissingLock, "Lock has files outside the EDAM closure.");

        // Canonical length-prefixed fields avoid delimiter ambiguity and input-order drift.
        StringBuilder lockText = new StringBuilder();
        Add(lockText, "cw.ext11.lock.v1");
        Add(lockText, contentLock.FlowId);
        Add(lockText, _edamDigest);
        foreach (EdamArtifactPin? provider in new[] { contentLock.FuseSoc, contentLock.Edalize })
        {
            Add(lockText, provider.Id);
            Add(lockText, provider.Version);
            Add(lockText, provider.Sha256);
        }
        foreach (EdamSourceFile file in sources.Values)
        {
            Add(lockText, file.Path);
            Add(lockText, file.Sha256);
        }
        foreach (EdamDependencyPin dep in deps.Values)
        {
            Add(lockText, dep.Id);
            Add(lockText, dep.Sha256);
        }
        string lockDigest = Hash(Encoding.UTF8.GetBytes(lockText.ToString()));
        StringBuilder planText = new StringBuilder();
        Add(planText, "cw.ext11.plan.v1");
        Add(planText, contentLock.FlowId);
        Add(planText, edamName);
        Add(planText, topLevel);
        Add(planText, lockDigest);
        foreach (EdamSourceFile file in sources.Values)
        {
            Add(planText, file.Path);
            Add(planText, file.FileType);
        }
        string generatedDigest = Hash(Encoding.UTF8.GetBytes(planText.ToString()));
        ExternalEdaFlowPlan plan = new ExternalEdaFlowPlan(
            contentLock.FlowId, lockDigest,
            Array.AsReadOnly(new[] { "edam.read-only/v1", "flow.content-lock.asserted/v1" }),
            Array.AsReadOnly(new[] { "unqualified.edam-filelist", "unqualified.dependency-closure" }),
            RequiresNestedProcessIsolation: true,
            GeneratedPlanDigest: generatedDigest);
        _snapshot = new EdamReadOnlySnapshot(
            plan, edamName, topLevel,
            Array.AsReadOnly(sources.Values.ToArray()),
            Array.AsReadOnly(deps.Values.ToArray()),
            contentLock.FuseSoc with { },
            contentLock.Edalize with { },
            lockDigest);
    }

    public Task<ExternalEdaFlowPlan> PlanAsync(
        string PinnedFlowDescriptionDigest, CancellationToken cancellationToken)
    {
        CheckRequest(PinnedFlowDescriptionDigest, cancellationToken);
        return Task.FromResult(_snapshot.FlowPlan);
    }

    /// <summary>Read-only filelist/closure, never a filesystem or tool qualification.</summary>
    public Task<EdamReadOnlySnapshot> DescribeAsync(
        string pinnedEdamSha256, CancellationToken cancellationToken = default)
    {
        CheckRequest(pinnedEdamSha256, cancellationToken);
        return Task.FromResult(_snapshot);
    }

    private void CheckRequest(string digest, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(digest, _edamDigest, StringComparison.Ordinal))
            throw Refuse(Ext11RefusalCodes.MissingLock, "Requested EDAM digest differs from frozen input.");
    }

    private static void StrictKeys(JsonElement element, string[] allowed)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw Refuse(Ext11RefusalCodes.InvalidEdam, "Expected EDAM JSON object.");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
                throw Refuse(Ext11RefusalCodes.InvalidEdam, "Duplicate JSON property.");
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
                throw Refuse(Ext11RefusalCodes.UnsupportedRisk,
                    "Unknown EDAM field (may be executable configuration).");
        }
        if (seen.Count != allowed.Length)
            throw Refuse(Ext11RefusalCodes.InvalidEdam, "Required EDAM property missing.");
    }

    private static string StringField(JsonElement parent, string field)
    {
        JsonElement value = parent.GetProperty(field);
        if (value.ValueKind != JsonValueKind.String)
            throw Refuse(Ext11RefusalCodes.InvalidEdam, "EDAM value must be a string.");
        return value.GetString()!;
    }

    private static string SingleTopLevel(JsonElement root)
    {
        JsonElement topLevels = root.GetProperty("toplevel");
        if (topLevels.ValueKind != JsonValueKind.Array ||
            topLevels.GetArrayLength() != 1 ||
            topLevels[0].ValueKind != JsonValueKind.String)
            throw Refuse(Ext11RefusalCodes.InvalidEdam,
                "Expected a single-element EDAM toplevel string array.");
        string? top = topLevels[0].GetString();
        if (!SafeModuleName(top))
            throw Refuse(Ext11RefusalCodes.InvalidEdam, "Unsafe EDAM top-level.");
        return top!;
    }

    // Do not admit scripts/foreign files disguised as HDL just by labeling file_type.
    // Include-file headers (.svh/.vh) require different EDAM handling and are
    // intentionally unsupported by this restricted filelist.
    private static bool SafeFileTypeAndExtension(string path, string type) => type switch
    {
        "systemVerilogSource" => path.EndsWith(".sv", StringComparison.Ordinal),
        "verilogSource" => path.EndsWith(".v", StringComparison.Ordinal),
        "vhdlSource" => path.EndsWith(".vhd", StringComparison.Ordinal) ||
                         path.EndsWith(".vhdl", StringComparison.Ordinal),
        _ => false
    };

    private static bool SafeModuleName(string? s) =>
        s is { Length: > 0 and <= 128 } &&
        (char.IsAsciiLetter(s[0]) || s[0] == '_') &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static bool SafeIdentifier(string? s, int max) =>
        s is { Length: > 0 } && s.Length <= max &&
        char.IsAsciiLetterOrDigit(s[0]) &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool SafePath(string? path)
    {
        if (path is not { Length: > 0 and <= 240 } ||
            path.StartsWith('/') || path.EndsWith('/') || path.Contains("//"))
            return false;
        if (!path.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '/'))
            return false;
        // Reject OS aliases: leading/trailing dots and Win32 reserved device names,
        // even on Linux, so replay identities cannot change across Windows hosts.
        return path.Split('/').All(part =>
            part is not ("" or "." or "..") && !part.StartsWith('.') &&
            !part.EndsWith('.') && !WindowsReservedDevice(part));
    }

    private static bool WindowsReservedDevice(string segment)
    {
        string stem = segment.Split('.')[0];
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("NUL", StringComparison.OrdinalIgnoreCase))
            return true;
        return stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
             stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) &&
            stem[3] is >= '1' and <= '9';
    }

    private static bool IsSha256(string? s) =>
        s is { Length: 64 } &&
        s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static void CheckProvider(EdamArtifactPin pin, string requiredId)
    {
        if (pin is null || pin.Id != requiredId || !IsSha256(pin.Sha256) ||
            !SafePinnedVersion(pin.Version))
            throw Refuse(Ext11RefusalCodes.MissingLock,
                "Provider version/digest is unpinned, ambiguous or wrong.");
    }

    private static bool SafePinnedVersion(string? v)
    {
        if (v is not { Length: >= 5 and <= 64 } ||
            !v.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+') ||
            !char.IsAsciiDigit(v[0]) || v.Split('.').Length < 3)
            return false;
        return v.Split('.')[0..3].All(part => part.Length > 0 && part.All(char.IsAsciiDigit));
    }

    private static void Add(StringBuilder text, string value) =>
        text.Append(Encoding.UTF8.GetByteCount(value)).Append(':').Append(value);

    private static string Hash(byte[] value) =>
        Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

    private static EdamPlanRefusalException Refuse(string code, string reason) =>
        new(code, reason);
}

/// <summary>
/// Review-only isolation requirements. These are NOT installed or enforced by this API.
/// A future separately reviewed OS-specific runner must attest actual mounts, identity,
/// network/child namespaces, limits, pin verification and process-tree termination.
/// </summary>
public sealed record ProposedEdaSandboxPolicy(
    string InputMount,
    string OutputMount,
    bool NetworkDenied,
    bool HostSecretsDenied,
    bool ImplicitPathDenied,
    bool KillEntireProcessTree,
    int MaxDescendants,
    long MaxOutputBytes,
    TimeSpan Timeout)
{
    public static ProposedEdaSandboxPolicy RestrictedDefault { get; } =
        new("/input", "/output", true, true, true, true, 16, 16_777_216,
            TimeSpan.FromMinutes(2));

    public IReadOnlyList<string> Review()
    {
        List<string> findings = new List<string>();
        if (InputMount != "/input" || OutputMount != "/output")
            findings.Add("CW-EXT11-MOUNT: fixed /input and /output required.");
        if (!NetworkDenied)
            findings.Add("CW-EXT11-NET: network access must be disabled.");
        if (!HostSecretsDenied)
            findings.Add("CW-EXT11-SECRETS: HOME, tokens and workspace secrets denied.");
        if (!ImplicitPathDenied)
            findings.Add("CW-EXT11-PATH-ENV: implicit PATH forbidden.");
        if (!KillEntireProcessTree)
            findings.Add("CW-EXT11-TREE: child process tree kill required.");
        if (MaxDescendants is < 1 or > 16 || MaxOutputBytes is < 1 or > 16_777_216 ||
            Timeout <= TimeSpan.Zero || Timeout > TimeSpan.FromMinutes(2))
            findings.Add("CW-EXT11-BUDGET: invalid process/output/time bounds.");
        return Array.AsReadOnly(findings.ToArray());
    }
}

/// <summary>
/// Intentionally no native executor, shell, Python, ToolBridge or escape hatch.
/// Even a reviewed-looking policy plus caller-provided approval cannot substitute
/// for a real independently attested sandbox implementation.
/// </summary>
public sealed class RefusingIsolatedEdaFlowExecutor
{
    public Task ExecuteAsync(ExternalEdaFlowPlan? plan, string? userApproval,
        ProposedEdaSandboxPolicy? policy, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        throw new EdamPlanRefusalException(Ext11RefusalCodes.NoSandbox,
            "No attested portable sandbox/child-process authority; execution is disabled.");
    }
}
