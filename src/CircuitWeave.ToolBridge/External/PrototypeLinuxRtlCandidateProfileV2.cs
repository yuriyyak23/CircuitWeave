using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Explicit local Prototype profile for a candidate RTL invocation. Reading this
/// profile never qualifies the toolchain or enables the production publisher.
/// </summary>
public sealed record PrototypeLinuxRtlCandidateProfileV2(
    string ProfileSha256,
    string ToolchainDirectory,
    string EmitterSha256,
    string PackageArchivePath,
    string PackageArchiveSha256,
    string BubblewrapPath,
    string BubblewrapSha256,
    string LauncherPath,
    string LauncherSha256,
    string CgroupParent,
    string CandidateOutputRoot,
    long CpuQuotaMicros,
    long CpuPeriodMicros,
    long MemoryBytes,
    int MaximumProcesses,
    int WallMilliseconds,
    long MaximumInputBytes,
    long MaximumOutputBytes,
    int MaximumOutputInodes,
    IReadOnlyList<string> ProvenanceGaps)
{
    public const string Schema = "circuitweave.linux-rtl-candidate-emitter-profile/v2";
    public const string Mode = "Prototype";
    public const int MaximumProfileBytes = 16_384;

    private static readonly Regex ShaPattern = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);

    public static PrototypeLinuxRtlCandidateProfileV2 Read(
        ReadOnlySpan<byte> utf8,
        string expectedProfileSha256)
    {
        if (utf8.Length is < 1 or > MaximumProfileBytes || !IsSha(expectedProfileSha256) ||
            !string.Equals(Convert.ToHexStringLower(SHA256.HashData(utf8)), expectedProfileSha256,
                StringComparison.Ordinal))
            throw Refuse("profile bytes or external profile SHA are invalid");

        using JsonDocument document = JsonDocument.Parse(utf8.ToArray(),
            new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement root = document.RootElement;
        RequireProperties(root, "schema", "status", "requestedMode", "effectiveMode", "toolchain",
            "isolation", "budget", "candidateOutputRoot", "provenanceGaps");
        if (String(root, "schema") != Schema || String(root, "status") != "Proposed" ||
            String(root, "requestedMode") != Mode || String(root, "effectiveMode") != Mode)
            throw Refuse("profile schema, status, or explicit mode differs");

        JsonElement toolchain = Property(root, "toolchain");
        RequireProperties(toolchain, "directory", "executable", "executableSha256", "packageArchivePath", "packageArchiveSha256");
        string toolchainDirectory = Absolute(String(toolchain, "directory"));
        string executable = String(toolchain, "executable");
        if (executable != "/toolchain/bin/firtool")
            throw Refuse("emitter executable path is outside the fixed invocation");
        string emitterSha = Sha(String(toolchain, "executableSha256"));
        string packageArchivePath = Absolute(String(toolchain, "packageArchivePath"));
        string archiveSha = Sha(String(toolchain, "packageArchiveSha256"));

        JsonElement isolation = Property(root, "isolation");
        RequireProperties(isolation, "mechanism", "bubblewrapPath", "bubblewrapSha256", "launcherPath",
            "launcherSha256", "cgroupParent", "network", "readOnlyToolchain", "readOnlyInput", "boundedTmpfsOutput");
        string bwrap = Absolute(String(isolation, "bubblewrapPath"));
        string launcher = Absolute(String(isolation, "launcherPath"));
        string cgroupParent = Absolute(String(isolation, "cgroupParent"));
        if (String(isolation, "mechanism") != "cgroup-v2+bubblewrap" ||
            bwrap != "/usr/bin/bwrap" || launcher != "/usr/bin/dash" ||
            !cgroupParent.StartsWith("/sys/fs/cgroup/cw.slice/", StringComparison.Ordinal) ||
            cgroupParent.Contains("..", StringComparison.Ordinal) ||
            Bool(isolation, "network") || !Bool(isolation, "readOnlyToolchain") ||
            !Bool(isolation, "readOnlyInput") || !Bool(isolation, "boundedTmpfsOutput"))
            throw Refuse("isolation settings do not meet the fixed namespace contract");
        string bwrapSha = Sha(String(isolation, "bubblewrapSha256"));
        string launcherSha = Sha(String(isolation, "launcherSha256"));

        JsonElement budget = Property(root, "budget");
        RequireProperties(budget, "cpuQuotaMicros", "cpuPeriodMicros", "memoryBytes", "processes",
            "wallMilliseconds", "maximumInputBytes", "maximumOutputBytes", "maximumOutputInodes");
        long cpu = Long(budget, "cpuQuotaMicros");
        long period = Long(budget, "cpuPeriodMicros");
        long memory = Long(budget, "memoryBytes");
        int processes = checked((int)Long(budget, "processes"));
        int wall = checked((int)Long(budget, "wallMilliseconds"));
        long maxInput = Long(budget, "maximumInputBytes");
        long maxOutput = Long(budget, "maximumOutputBytes");
        int maxInodes = checked((int)Long(budget, "maximumOutputInodes"));
        if (cpu is < 1_000 or > 100_000 || period is < 10_000 or > 1_000_000 ||
            memory is < 16_777_216 or > 2_147_483_648 || processes is < 1 or > 128 ||
            wall is < 1_000 or > 120_000 || maxInput is < 1 or > 4_194_304 ||
            maxOutput is < 1 or > 16_777_216 || maxInodes is < 1 or > 4096)
            throw Refuse("resource budgets exceed the fixed v2 candidate bounds");

        string outputRoot = Absolute(String(root, "candidateOutputRoot"));
        JsonElement gapsElement = Property(root, "provenanceGaps");
        if (gapsElement.ValueKind != JsonValueKind.Array || gapsElement.GetArrayLength() is < 1 or > 16)
            throw Refuse("explicit Prototype provenance gaps are required");
        string[] gaps = gapsElement.EnumerateArray().Select(value => value.GetString() ?? "").ToArray();
        if (gaps.Any(string.IsNullOrWhiteSpace) || gaps.Distinct(StringComparer.Ordinal).Count() != gaps.Length)
            throw Refuse("provenance gaps must be nonempty and unique");

        return new(expectedProfileSha256, toolchainDirectory, emitterSha, packageArchivePath, archiveSha, bwrap, bwrapSha,
            launcher, launcherSha, cgroupParent, outputRoot, cpu, period, memory, processes, wall,
            maxInput, maxOutput, maxInodes, gaps);
    }

    private static string Absolute(string value)
    {
        if (!Path.IsPathFullyQualified(value) || Path.GetFullPath(value) != value || value.Contains('\0'))
            throw Refuse("profile paths must be canonical absolute paths");
        return value;
    }

    private static string Sha(string value) => IsSha(value) ? value : throw Refuse("malformed SHA-256 pin");
    private static bool IsSha(string? value) => value is not null && ShaPattern.IsMatch(value);
    private static JsonElement Property(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item)
        ? item : throw Refuse("required profile property is missing");
    private static string String(JsonElement value, string name) => Property(value, name).GetString()
        ?? throw Refuse("profile string property is invalid");
    private static long Long(JsonElement value, string name) => Property(value, name).GetInt64();
    private static bool Bool(JsonElement value, string name) => Property(value, name).GetBoolean();

    private static void RequireProperties(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw Refuse("profile object is invalid");
        string[] actual = value.EnumerateObject().Select(property => property.Name).ToArray();
        if (actual.Distinct(StringComparer.Ordinal).Count() != actual.Length ||
            !actual.Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal)))
            throw Refuse("profile has duplicate, missing, or unknown properties");
    }

    private static InvalidDataException Refuse(string reason) => new("CW-RTL-CANDIDATE-V2-001: " + reason);
}
