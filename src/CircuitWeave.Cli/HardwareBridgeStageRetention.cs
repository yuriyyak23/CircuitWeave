using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Orchestration;
#if HARDWAREBRIDGE_CAPTURE_HOST
using HybridCPU.Compiler.HardwareBridge.CSharpCapture;
using HybridCPU.Compiler.HardwareBridge.SourceSnapshot;
#endif

namespace CircuitWeave.Cli;

internal sealed class HardwareBridgeStageRetention : IDisposable
{
    private static readonly string[] Required =
        ["--bridge-workspace", "--bridge-key-file", "--bridge-retention-manifest", "--bridge-retention-sha256"];

    public static HardwareBridgeStageRetention? Open(IReadOnlyDictionary<string, string> options,
        string? stagePath, string requestSha256, string? capture, string? snapshot, string? graph, CancellationToken token)
    {
        bool collect = options.TryGetValue("--bridge-collect", out string? collectValue);
        bool ledger = options.TryGetValue("--bridge-ledger-sha256", out string? ledgerPin);
#if !BRIDGE_PROJECT_PIN_V1
        if (ledger) throw new InvalidDataException("This Host lacks hardwarebridge/project-pin/v1.");
#endif
        if (!collect && !ledger && Required.All(key => !options.ContainsKey(key))) return null;
        if (stagePath is null || Required.Any(key => !options.ContainsKey(key)) || collect && collectValue != "true")
            throw new InvalidDataException("Bridge retention requires the stage store, workspace, key file and pinned reopen manifest.");
#if HARDWAREBRIDGE_CAPTURE_HOST
        token.ThrowIfCancellationRequested();
        VerifyCaptureAssembly(token);
        byte[] manifest = ReadBounded(options[Required[2]], 1, 1024 * 1024, token);
        if (Convert.ToHexStringLower(SHA256.HashData(manifest)) != options[Required[3]])
            throw new InvalidDataException("Bridge reopen manifest address mismatch.");
        using var json = JsonDocument.Parse(manifest, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 6 ||
            !root.TryGetProperty("runId", out var run) || run.ValueKind != JsonValueKind.String ||
            run.GetString() is not { Length: > 0 and <= 128 } runId || string.IsNullOrWhiteSpace(runId) || runId.Any(char.IsControl) ||
            !root.TryGetProperty("hasFreshCscEvidence", out var fresh) || fresh.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("compilerStageRoots", out var roots) || roots.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
            status.GetString() != "Reopened" ||
            !root.TryGetProperty("requestSha256", out var request) || request.ValueKind != JsonValueKind.String ||
            request.GetString() != requestSha256 ||
            !root.TryGetProperty("retention", out var pins) || pins.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Bridge reopen manifest does not identify the admitted request.");
        ValidateRootInventory(roots, token);
        var expected = JsonSerializer.Deserialize<CoreHlsProjectRetentionV1>(pins,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
                UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })
            ?? throw new InvalidDataException("Bridge reopen manifest has no retention pins.");
        if (capture is null || snapshot is null || graph is null ||
            expected.CaptureSha256 != capture.ToLowerInvariant() || expected.SnapshotSha256 != snapshot ||
            expected.CompilerGraphSha256 != graph)
            throw new InvalidDataException("Bridge retention differs from the admitted capture, snapshot or compiler graph.");
        // Stage ownership is queried live below. Never authorize a local file
        // using the historical compilerStageRoots inventory in the manifest.
        byte[] key = ReadBounded(options[Required[1]], 32, 32, token);
        try
        {
            var engine = new CoreHlsCaptureEngineV1(options[Required[0]], key, create: false);
            try
            {
#if BRIDGE_PROJECT_PIN_V1
                if (ledger)
                {
                    var current = engine.ReadProjectPin(expected.ProjectId, token);
                    if (current.Schema != "hardwarebridge/project-pin/v1" || current.Retention != expected ||
                        current.ProjectId != expected.ProjectId || current.LedgerSha256 != ledgerPin)
                        throw new InvalidDataException("Stale or incompatible HardwareBridge project pin.");
                }
#endif
                _ = engine.GetCompilerStageRoots(expected, token);
                if (collect) engine.CollectUnleasedCaptures(token);
                return new(engine, expected);
            }
            catch
            {
                engine.Dispose();
                throw;
            }
        }
        finally { CryptographicOperations.ZeroMemory(key); }
#else
        throw new InvalidDataException("This Host was built without HardwareBridge capture support.");
#endif
    }

#if HARDWAREBRIDGE_CAPTURE_HOST
    // Build pin consistency only. The deployment owner still controls the
    // bootstrap, runtime and lifetime of the loaded images.
    internal static void VerifyCaptureAssembly(CancellationToken token)
    {
        var pins = System.Reflection.CustomAttributeExtensions
            .GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(HardwareBridgeStageRetention).Assembly)
            .Where(item => item.Key == "BridgeCaptureAssemblySha256").ToArray();
#if !PINNED_BRIDGE_CAPTURE_SDK
        if (pins.Length == 0) return; // Existing project-reference builds.
#endif
        var sdk = typeof(CoreHlsCaptureEngineV1).Assembly;
        if (pins is not [{ Value: { Length: 64 } pin }] || !pin.All(char.IsAsciiHexDigit) ||
            sdk.GetName().Name != "HardwareBridge.CSharpCapture" || !Path.IsPathFullyQualified(sdk.Location))
            throw new InvalidDataException("Invalid HardwareBridge deployment pin.");
        using var stream = new FileStream(sdk.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > 128 * 1024 * 1024 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), Convert.FromHexString(pin)))
            throw new InvalidDataException("The capture SDK differs from the CLI build pin.");
        token.ThrowIfCancellationRequested();
    }

    private readonly CoreHlsCaptureEngineV1 engine;
    private readonly CoreHlsProjectRetentionV1 expected;
#if BRIDGE_PROJECT_PIN_V1
    private readonly CoreHlsCaptureRunV1? borrowedRun;

    internal HardwareBridgeStageRetention(CoreHlsCaptureEngineV1 engine, CoreHlsProjectRetentionV1 expected,
        CoreHlsCaptureRunV1 run) : this(engine, expected) => borrowedRun = run;
#endif

    private HardwareBridgeStageRetention(CoreHlsCaptureEngineV1 engine, CoreHlsProjectRetentionV1 expected)
    {
        this.engine = engine;
        this.expected = expected;
    }

    private static byte[] ReadBounded(string path, int minimum, int maximum, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var file = new FileInfo(path);
        for (FileSystemInfo? item = file; item is not null;
             item = item is FileInfo leaf ? leaf.Directory : ((DirectoryInfo)item).Parent)
            if (!item.Exists || (item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Missing or linked Bridge input.");
        using var input = File.OpenRead(file.FullName);
        long length = input.Length;
        if (length < minimum || length > maximum)
            throw new InvalidDataException("Invalid Bridge input size.");
        var bytes = new byte[(int)length];
        try
        {
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1 || input.Length != length)
                throw new InvalidDataException("Bridge input changed while reading.");
            token.ThrowIfCancellationRequested();
            return bytes;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw;
        }
    }
#endif

    internal Action? CheckInputs { get; init; }
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
    internal CoreHlsAdvanceUncertainException? Unconfirmed { get; private set; }
#endif
    internal string? ApprovedScalarRequestSha256 { get; init; }
    internal string? ApprovedTargetFramework { get; init; }
    internal string? ApprovedConfiguration { get; init; }

    internal void RequireIdentity(string? capture, string? snapshot, string? graph)
    {
#if HARDWAREBRIDGE_CAPTURE_HOST
        if (capture?.ToLowerInvariant() == expected.CaptureSha256 && snapshot == expected.SnapshotSha256 &&
            graph == expected.CompilerGraphSha256) return;
#endif
        throw new InvalidDataException("Reopened request differs from the leased project and compiler graph.");
    }

    // Historical rows are data, never proof of live ownership.
    private static void ValidateRootInventory(JsonElement roots, CancellationToken token)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (roots.GetArrayLength() > 256)
            throw new InvalidDataException("Bridge stage root budget exceeded.");
        HashSet<(string Stage, string Key)> seen = new HashSet<(string Stage, string Key)>();
        foreach (JsonElement row in roots.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Count() != 4 ||
                !row.TryGetProperty("stage", out JsonElement name) || name.ValueKind != JsonValueKind.String ||
                name.GetString() is not { Length: > 0 and <= 64 } stage ||
                !stage.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.') ||
                !row.TryGetProperty("stageKeySha256", out JsonElement key) || key.ValueKind != JsonValueKind.String ||
                !Digest(key.GetString()) || !seen.Add((stage, key.GetString()!)) ||
                !row.TryGetProperty("artifactSha256", out JsonElement artifact) || artifact.ValueKind != JsonValueKind.String ||
                !Digest(artifact.GetString()) || !row.TryGetProperty("workspaceOwned", out JsonElement owned) ||
                owned.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid or duplicate Bridge stage root.");
        }
    }

    public IEnumerable<string> FindCheckpoints(CompilerStageGraph prefix, CancellationToken token)
    {
        CheckInputs?.Invoke();
#if HARDWAREBRIDGE_CAPTURE_HOST
        var (_, addresses) = StageArtifacts(prefix, token);
        var selection = engine.FindCompilerCheckpoints(expected, addresses, token);
        if (selection.Roots.Any(root => !root.WorkspaceOwned || root.Stage != "checkpoint"))
            throw new InvalidDataException("Bridge returned a checkpoint outside the retained workspace.");
        return selection.Roots.Select(root => root.StageKeySha256);
#else
        return [];
#endif
    }

#if HARDWAREBRIDGE_CAPTURE_HOST
    private static (List<CoreHlsCompilerStageArtifactV1> Nodes, string[] Addresses) StageArtifacts(CompilerStageGraph graph, CancellationToken token)
    {
        var nodes = new List<CoreHlsCompilerStageArtifactV1>();
        var addresses = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var stage in graph.Keys)
        {
            token.ThrowIfCancellationRequested();
            var node = new CoreHlsCompilerStageArtifactV1(JsonSerializer.SerializeToUtf8Bytes(stage),
                stage.Dependencies.Select(parent => addresses[parent]).ToArray());
            addresses.Add(stage.Digest, node.ComputeSha256());
            nodes.Add(node);
        }
        return (nodes, graph.Keys.Select(key => addresses[key.Digest]).ToArray());
    }
#endif

    internal Action<CancellationToken>? RenewRunLease
    {
        get
        {
#if BRIDGE_PROJECT_PIN_V1
            if (borrowedRun is { } run) return token =>
            {
                CheckInputs?.Invoke();
                engine.RenewLease(run, token);
            };
#endif
            return null;
        }
    }

    public void CommitRetained(CompilerStageGraph graph, byte[] manifest, CancellationToken token)
    {
        CheckInputs?.Invoke();
#if HARDWAREBRIDGE_CAPTURE_HOST
        var (nodes, addresses) = StageArtifacts(graph, token);
        // The checkpoint stores one payload for the complete graph. Preserve that
        // exact envelope at its root and share dependency nodes across variants.
        var checkpoint = new CoreHlsCompilerStageArtifactV1(manifest, addresses);
        nodes.Add(checkpoint);
        var root = new CoreHlsCompilerStageRootV1("checkpoint",
            Convert.ToHexStringLower(SHA256.HashData(manifest)), checkpoint.ComputeSha256());
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
        if (Unconfirmed is not null) throw Unconfirmed;
        try { engine.PublishCompilerStageGraph(expected, root, nodes, token); }
        catch (CoreHlsAdvanceUncertainException ex)
        {
            Unconfirmed = ex;
            throw;
        }
#else
        engine.PublishCompilerStageGraph(expected, root, nodes, token);
#endif
#endif
    }

    public bool WithRetained(string manifest, Action<byte[]> use, CancellationToken token)
    {
        CheckInputs?.Invoke();
#if HARDWAREBRIDGE_CAPTURE_HOST
        return engine.WithRetainedCompilerCheckpoint(expected, manifest, use, token);
#else
        return false;
#endif
    }

    public byte[]? OpenRetained(string manifest, CancellationToken token)
    {
        byte[]? result = null;
        bool owned = WithRetained(manifest, payload => result = payload, token);
        token.ThrowIfCancellationRequested();
        return owned ? result : null;
    }

    public void Dispose()
    {
#if HARDWAREBRIDGE_CAPTURE_HOST
#if BRIDGE_PROJECT_PIN_V1
        if (borrowedRun is not null) return;
#endif
        engine.Dispose();
#endif
    }
}
