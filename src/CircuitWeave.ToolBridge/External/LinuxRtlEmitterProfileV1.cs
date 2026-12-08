using System.Text.Json;

namespace CircuitWeave.ToolBridge.External;

/// <summary>
/// Reader for the deliberately non-executable RTL emitter profile proposal. This reader
/// only accepts the one pinned CIRCT/bwrap Linux shape; parsing it never authorizes launch.
/// </summary>
public sealed record LinuxRtlEmitterProfileV1(string FirtoolSha256, string BubblewrapSha256,
    long CpuMillis, long MemoryBytes, int Pids, int WallMillis, long MaxInputBytes,
    long MaxOutputBytes, string InputMount, string OutputMount, string OutputRelativePath)
{
    public const string Schema = "circuitweave.linux-rtl-emitter-profile/v1";
    public const int MaximumProfileBytes = 16_384;
    private const string FirtoolPin = "bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2";
    private const string BubblewrapPin = "d3a6c1b6b0e0474eaed6dbd055c0d601fd875af153976a0dc4aae75f4ea10868";

    public static LinuxRtlEmitterProfileV1 Read(ReadOnlySpan<byte> utf8)
    {
        if (utf8.Length is < 1 or > MaximumProfileBytes)
            throw new InvalidDataException("CW-RTL-PROFILE-001: profile size is outside the bounded reader limit");
        using JsonDocument document = JsonDocument.Parse(utf8.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        JsonElement root = document.RootElement;
        RequireProperties(root, "schema", "status", "emitter", "isolation", "budget", "mounts", "output");
        if (String(root, "schema") != Schema || String(root, "status") != "Proposed")
            Refuse("unsupported schema or profile status");
        JsonElement emitter = Property(root, "emitter");
        RequireProperties(emitter, "id", "version", "sha256", "argv");
        if (String(emitter, "id") != "circt-firtool" || String(emitter, "version") != "firtool-1.160.0" ||
            String(emitter, "sha256") != FirtoolPin) Refuse("emitter pin differs from the qualified input pin");
        JsonElement argv = Property(emitter, "argv");
        if (argv.ValueKind != JsonValueKind.Array || argv.GetArrayLength() != 4 ||
            argv[0].GetString() != "/input/design.mlir" || argv[1].GetString() != "--verilog" ||
            argv[2].GetString() != "-o" || argv[3].GetString() != "/output/candidate.sv")
            Refuse("emitter argv is outside the fixed profile");

        JsonElement isolation = Property(root, "isolation");
        RequireProperties(isolation, "mechanism", "bubblewrapPath", "bubblewrapSha256", "cgroupPath", "cgroupV2", "network", "readOnlyRoot");
        if (String(isolation, "mechanism") != "cgroup-v2+bubblewrap" ||
            String(isolation, "bubblewrapPath") != "/usr/bin/bwrap" ||
            String(isolation, "cgroupPath") != "/sys/fs/cgroup/cw-hwtool" ||
            String(isolation, "bubblewrapSha256") != BubblewrapPin ||
            !Bool(isolation, "cgroupV2") || Bool(isolation, "network") || !Bool(isolation, "readOnlyRoot"))
            Refuse("isolation requirements differ from the fixed profile");

        JsonElement budget = Property(root, "budget");
        RequireProperties(budget, "cpuMillis", "memoryBytes", "pids", "wallMillis", "maxInputBytes", "maxOutputBytes");
        long cpu = Long(budget, "cpuMillis"), memory = Long(budget, "memoryBytes");
        int pids = checked((int)Long(budget, "pids"));
        int wall = checked((int)Long(budget, "wallMillis"));
        long input = Long(budget, "maxInputBytes"), output = Long(budget, "maxOutputBytes");
        if (cpu != 30_000 || memory != 1_073_741_824 || pids != 32 || wall != 120_000 ||
            input != 4_194_304 || output != 16_777_216) Refuse("resource budget differs from the fixed profile");

        JsonElement mounts = Property(root, "mounts");
        RequireProperties(mounts, "toolchain", "input", "output", "tmpfsBytes");
        if (String(mounts, "toolchain") != "ro:/opt/cw/firtool-1.160.0:/toolchain" ||
            String(mounts, "input") != "ro:request-design.mlir:/input/design.mlir" ||
            String(mounts, "output") != "rw:private-staging:/output" || Long(mounts, "tmpfsBytes") != 67_108_864)
            Refuse("mount policy differs from the fixed profile");

        JsonElement outputElement = Property(root, "output");
        RequireProperties(outputElement, "relativePath", "format");
        if (String(outputElement, "relativePath") != "candidate.sv" || String(outputElement, "format") != "systemverilog")
            Refuse("output contract differs from the fixed profile");
        return new(FirtoolPin, BubblewrapPin, cpu, memory, pids, wall, input, output,
            "ro:request-design.mlir:/input/design.mlir", "rw:private-staging:/output", "candidate.sv");
    }

    private static JsonElement Property(JsonElement value, string name) => value.TryGetProperty(name, out JsonElement item)
        ? item : throw new InvalidDataException("RTL profile missing property: " + name);
    private static string String(JsonElement value, string name) => Property(value, name).GetString()
        ?? throw new InvalidDataException("RTL profile property must be a string: " + name);
    private static long Long(JsonElement value, string name) => Property(value, name).GetInt64();
    private static bool Bool(JsonElement value, string name) => Property(value, name).GetBoolean();
    private static void RequireProperties(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(names.Order()) is false)
            Refuse("unexpected profile object properties");
    }
    private static void Refuse(string reason) => throw new InvalidDataException("CW-RTL-PROFILE-001: " + reason);
}
