using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsExactCaptureBindingV1
{
    private static readonly string[] ExecutionOptions =
    [
        "--execution-evidence", "--execution-evidence-sha256", "--observer-public-key",
        "--observer-public-key-sha256", "--observer-signature", "--observer-nonce-sha256",
        "--isolation-receipt", "--observer-interval", "--source-observation"
    ];

    private static readonly string[] ScopeOptions =
        ["--observer-attempt-id", "--observer-session-sha256", "--observer-selection-sha256", "--observer-appcontainer-sid"];

    private sealed record ExecutionScope(Guid AttemptId, string SessionSha256, string SelectionSha256,
        string RequestSha256, string SnapshotSha256, string AppContainerSid);

    private sealed record ScopedStatement(string Schema, ExecutionScope Scope, string IsolationReceiptSchema,
        Challenge Challenge, Interval Interval, string BindingSha256, JsonElement Binding,
        Raw[] Raw, bool SdkClosureComplete, string Admission);

    private static bool ProfileSid(string value) =>
        value is { Length: <= 128 } && value.StartsWith("S-1-15-2-", StringComparison.Ordinal) &&
        value.Split('-') is { Length: 11 } parts && parts.Skip(4).All(part =>
            uint.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out var number) && number.ToString(System.Globalization.CultureInfo.InvariantCulture) == part);

    private sealed record Deployment(string AssemblyFullName, Guid AssemblyMvid, string AssemblySha256,
        string RuntimeVersion, string ProcessArchitecture, string CoreLibSha256, string ProcessImageSha256);
    private sealed record Challenge(string BuildRunId, string NonceSha256, DateTimeOffset StartUtc,
        DateTimeOffset EndUtc, string ExecutorSha256, string ProbeSha256, string CompilerSha256,
        string ObserverKeySha256, string EnvironmentSha256, string BaselineSha256, string Owner,
        string SourceRoot, Deployment Deployment);
    private sealed record Interval(DateTimeOffset ObservationStartedUtc, DateTimeOffset EvaluationStartedUtc,
        DateTimeOffset EvaluationFinishedUtc, DateTimeOffset ObservationFinishedUtc, string FileSystemTraceSha256,
        string RuntimeTraceSha256, string ObserverIntervalSha256, string IsolationReceiptSha256,
        string SourceObservationSha256, string? GeneratorRequestPinsSha256);
    private sealed record Raw(string? NodeKey, string Role, string Sha256, long ByteLength);
    private sealed record Statement(string Schema, Challenge Challenge, Interval Interval,
        string BindingSha256, JsonElement Binding, Raw[] Raw, bool SdkClosureComplete, string Admission);
    private sealed record Isolation(string Schema, string BuildRunId, string NonceSha256,
        string ExecutorSha256, string SourceRoot, string BaselineSha256, string EnvironmentSha256,
        string RunManifestSha256, DateTimeOffset StartedUtc, DateTimeOffset FinishedUtc,
        string FileSystemPolicy, string NetworkPolicy, string SourcePolicy, string[] NodeKeys);
    private sealed record Observation(string Schema, string Owner, string RunId, string Root, string BaselineSha256,
        string BeforeSha256, string AfterSha256, int BeforeFiles, int AfterFiles, string[] ChangedPaths,
        [property: JsonPropertyName("observation")] string ObservationKind, string Limitation);
    private sealed record Observer(string Schema, string BuildRunId, string NonceSha256, string ExecutorSha256,
        string RunManifestSha256, string EvaluationSha256, DateTimeOffset StartedUtc, DateTimeOffset FinishedUtc,
        ulong EvaluatorProcessKey, string EnvironmentBeforeSha256, string EnvironmentAfterSha256,
        string FileSystemTraceSha256, string RuntimeTraceSha256, string IsolationReceiptSha256,
        long DroppedEvents, string[] LoadedImages, Launch[] Nodes, Probe[] Probes);
    private sealed record Launch(string NodeKey, string LaunchRunId, ulong ParentProcessKey,
        ulong ChildProcessKey, string ResponseSha256, string TargetInputReceiptSha256);
    private sealed record Probe(long Sequence, DateTimeOffset TimestampUtc, ulong ProcessKey, string Path,
        string Operation, string Result, string? Sha256);

    private static readonly JsonSerializerOptions ObserverJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true
    };

    // The pinned key authenticates bytes for review. Neither a CLI key nor a scoped
    // statement confers signer authority, proves isolation or spends a host nonce.
    private static void ReviewExecution(Dictionary<string, string> options, byte[] report, byte[] graph, string? snapshot)
    {
        static InvalidDataException Invalid(string scope) => new("HB execution evidence mismatch: " + scope);
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static T Parse<T>(byte[] bytes) where T : class =>
            JsonSerializer.Deserialize<T>(bytes, ObserverJson) ?? throw Invalid("missing document");
        long reviewStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var openedUtc = DateTimeOffset.UtcNow;
        var bytes = ReadPinned(options["--execution-evidence"], options["--execution-evidence-sha256"],
            1024 * 1024, "execution statement");
        var key = ReadPinned(options["--observer-public-key"], options["--observer-public-key-sha256"],
            1024, "observer key");
        var signature = ReadBounded(options["--observer-signature"], 64, "observer signature");
        using var verifier = ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(key, out int consumed);
        if (consumed != key.Length || signature.Length != 64 ||
            verifier.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
            !verifier.VerifyData(bytes, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw Invalid("observer signature");
        // Select the strict reader from independent host options. No fallback
        // between versions and no nonce consumption or policy promotion here.
        Statement statement;
        bool scoped = options.ContainsKey("--observer-attempt-id");
        if (scoped)
        {
            var signed = Parse<ScopedStatement>(bytes);
            if (signed.IsolationReceiptSchema != "hardwarebridge/isolation-receipt/v1" ||
                signed.Scope is not { } scope || !Guid.TryParseExact(options["--observer-attempt-id"], "D", out var attempt) ||
                attempt == Guid.Empty || scope.AttemptId != attempt ||
                !Pin(scope.SessionSha256) || scope.SessionSha256 != options["--observer-session-sha256"] ||
                !Pin(scope.SelectionSha256) || scope.SelectionSha256 != options["--observer-selection-sha256"] ||
                !Pin(scope.RequestSha256) || scope.RequestSha256 != options["--request-sha256"].ToLowerInvariant() ||
                !Pin(scope.SnapshotSha256) || scope.SnapshotSha256 != snapshot ||
                !ProfileSid(scope.AppContainerSid) || scope.AppContainerSid != options["--observer-appcontainer-sid"])
                throw Invalid("independent invocation scope");
            statement = new(signed.Schema, signed.Challenge, signed.Interval, signed.BindingSha256,
                signed.Binding, signed.Raw, signed.SdkClosureComplete, signed.Admission);
        }
        else statement = Parse<Statement>(bytes);
        var c = statement.Challenge;
        var i = statement.Interval;
        var binding = statement.Binding;
        if (statement.Schema != (scoped ? "hardwarebridge/execution-evidence/v2" : "hardwarebridge/execution-evidence/v1") ||
            statement is not { SdkClosureComplete: false,
                Admission: "NotAdmitted", Raw.Length: > 0 and <= 4096 } ||
            !Encoding.UTF8.GetBytes(binding.GetRawText()).AsSpan().SequenceEqual(report) ||
            statement.BindingSha256 != Convert.ToHexStringLower(SHA256.HashData(report)) ||
            c.BuildRunId != options["--sdk-build-run-id"] || c.NonceSha256 != options["--observer-nonce-sha256"] ||
            c.ObserverKeySha256 != Convert.ToHexStringLower(SHA256.HashData(key)) ||
            string.IsNullOrWhiteSpace(c.Owner) || c.Owner.Length > 256 || c.Owner.Any(char.IsControl) ||
            !Path.IsPathFullyQualified(c.SourceRoot) || Path.GetFullPath(c.SourceRoot) != c.SourceRoot ||
            c.Deployment.AssemblyMvid == Guid.Empty || string.IsNullOrWhiteSpace(c.Deployment.AssemblyFullName) ||
            string.IsNullOrWhiteSpace(c.Deployment.RuntimeVersion) || string.IsNullOrWhiteSpace(c.Deployment.ProcessArchitecture) ||
            new[] { c.ObserverKeySha256, c.NonceSha256, c.EnvironmentSha256, c.BaselineSha256, c.ExecutorSha256,
                c.ProbeSha256, c.CompilerSha256, c.Deployment.AssemblySha256, c.Deployment.CoreLibSha256,
                c.Deployment.ProcessImageSha256 }.Any(pin => !Pin(pin)))
            throw Invalid("challenge or exact Csc binding");
        if (new[] { c.StartUtc, c.EndUtc, i.ObservationStartedUtc, i.ObservationFinishedUtc,
                i.EvaluationStartedUtc, i.EvaluationFinishedUtc }.Any(t => t.Offset != TimeSpan.Zero) ||
            c.StartUtc > i.ObservationStartedUtc || i.ObservationStartedUtc > i.EvaluationStartedUtc ||
            i.EvaluationStartedUtc >= i.EvaluationFinishedUtc || i.EvaluationFinishedUtc >= i.ObservationFinishedUtc ||
            i.ObservationFinishedUtc > openedUtc || openedUtc >= c.EndUtc)
            throw Invalid("observation window");
        using var evaluated = JsonDocument.Parse(graph);
        var closure = evaluated.RootElement.GetProperty("sdkImportClosure");
        if (closure.GetProperty("environmentSha256").GetString() != c.EnvironmentSha256)
            throw Invalid("evaluation environment");
        var raw = new Dictionary<(string?, string), Raw>();
        var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        var nodes = binding.GetProperty("nodes").EnumerateArray().ToArray();
        var keys = nodes.Select(n => n.GetProperty("nodeKey").GetString()!).ToArray();
        var targets = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var row in statement.Raw)
        {
            if (row is null || !Pin(row.Sha256) || row.ByteLength is < 1 or > 268435456 ||
                (row.Role == "targetArtifact"
                    ? row.NodeKey is null || !keys.Contains(row.NodeKey) || row.ByteLength > 134217728 || !targets.Add(row.Sha256)
                    : !raw.TryAdd((row.NodeKey, row.Role), row)) ||
                sizes.TryGetValue(row.Sha256, out long length) && length != row.ByteLength)
                throw Invalid("raw inventory");
            if (sizes.TryAdd(row.Sha256, row.ByteLength) && (total += row.ByteLength) > 1073741824)
                throw Invalid("raw byte budget");
        }
        long Require(string role, string? pin, string? node = null)
        {
            if (!raw.Remove((node, role), out var row) || pin is not null && row.Sha256 != pin)
                throw Invalid(role);
            return row.ByteLength;
        }
        T Document<T>(string option, string role, string pin, int limit) where T : class
        {
            long length = Require(role, pin);
            var data = ReadPinned(options[option], pin, limit, role);
            if (data.Length != length) throw Invalid(role);
            return Parse<T>(data);
        }
        string Field(string name) => binding.GetProperty(name).GetString() ?? throw Invalid(name);
        string manifest = Field("runManifestSha256");
        Require("executor", c.ExecutorSha256);
        Require("runManifest", manifest);
        Require("sdkInputManifest", Field("manifestSha256"));
        Require("capture", Field("captureSha256"));
        Require("fileSystemTrace", i.FileSystemTraceSha256);
        Require("runtimeTrace", i.RuntimeTraceSha256);
        if (i.GeneratorRequestPinsSha256 != options.GetValueOrDefault("--generator-request-pins-sha256")?.ToLowerInvariant())
            throw Invalid("generator request inventory");
        if (i.GeneratorRequestPinsSha256 is { } generator) Require("generatorRequestPins", generator);
        var receipt = Document<Isolation>("--isolation-receipt", "isolationReceipt", i.IsolationReceiptSha256, 4194304);
        var source = Document<Observation>("--source-observation", "sourceObservation", i.SourceObservationSha256, 4194304);
        var observer = Document<Observer>("--observer-interval", "observerInterval", i.ObserverIntervalSha256, 16777216);
        if (receipt is not { Schema: "hardwarebridge/isolation-receipt/v1", NetworkPolicy: "Deny",
                FileSystemPolicy: "PinnedReadOnlyInputsPrivateWrites", SourcePolicy: "DenyWrite" } ||
            receipt.BuildRunId != c.BuildRunId || receipt.NonceSha256 != c.NonceSha256 ||
            receipt.ExecutorSha256 != c.ExecutorSha256 || receipt.SourceRoot != c.SourceRoot ||
            receipt.BaselineSha256 != c.BaselineSha256 || receipt.EnvironmentSha256 != c.EnvironmentSha256 ||
            receipt.RunManifestSha256 != manifest || !receipt.NodeKeys.SequenceEqual(keys) ||
            receipt.StartedUtc.Offset != TimeSpan.Zero || receipt.FinishedUtc.Offset != TimeSpan.Zero ||
            receipt.StartedUtc < c.StartUtc || receipt.StartedUtc > i.ObservationStartedUtc ||
            receipt.FinishedUtc < i.ObservationFinishedUtc || receipt.FinishedUtc > DateTimeOffset.UtcNow)
            throw Invalid("isolation scope");
        if (source is not { Schema: "hardwarebridge/source-write-observation/v1", ObservationKind: "NoDifferenceObserved",
                BeforeFiles: > 0 and <= 100000, ChangedPaths.Length: 0 } ||
            source.BeforeFiles != source.AfterFiles || source.Owner != c.Owner || source.RunId != c.BuildRunId ||
            source.Root != c.SourceRoot || source.BaselineSha256 != c.BaselineSha256 ||
            source.BeforeSha256 != c.BaselineSha256 || source.AfterSha256 != c.BaselineSha256)
            throw Invalid("source observation");
        if (observer is not { Schema: "hardwarebridge/observer-interval/v1", DroppedEvents: 0,
                EvaluatorProcessKey: > 0, Nodes.Length: > 0 and <= 65, LoadedImages.Length: > 0 and <= 20000,
                Probes.Length: > 0 and <= 65536 } ||
            observer.BuildRunId != c.BuildRunId || observer.NonceSha256 != c.NonceSha256 ||
            observer.ExecutorSha256 != c.ExecutorSha256 || observer.RunManifestSha256 != manifest ||
            observer.EvaluationSha256 != Field("evaluationSha256") ||
            !observer.StartedUtc.EqualsExact(i.ObservationStartedUtc) ||
            !observer.FinishedUtc.EqualsExact(i.ObservationFinishedUtc) ||
            observer.EnvironmentBeforeSha256 != c.EnvironmentSha256 || observer.EnvironmentAfterSha256 != c.EnvironmentSha256 ||
            observer.FileSystemTraceSha256 != i.FileSystemTraceSha256 || observer.RuntimeTraceSha256 != i.RuntimeTraceSha256 ||
            observer.IsolationReceiptSha256 != i.IsolationReceiptSha256)
            throw Invalid("observer interval");
        var launches = observer.Nodes.ToDictionary(n => n.NodeKey, StringComparer.Ordinal);
        var children = observer.Nodes.Select(n => n.ChildProcessKey).ToHashSet();
        if (children.Count != nodes.Length || children.Contains(0) || children.Contains(observer.EvaluatorProcessKey))
            throw Invalid("process coverage");
        foreach (var node in nodes)
        {
            string Value(string name) => node.GetProperty(name).GetString() ?? throw Invalid(name);
            string id = Value("nodeKey");
            if (!launches.Remove(id, out var launch) || launch.LaunchRunId != Value("launchRunId") ||
                launch.ResponseSha256 != Value("responseSha256") ||
                launch.TargetInputReceiptSha256 != Value("targetInputReceiptSha256") ||
                launch.ParentProcessKey == 0 || launch.ParentProcessKey == observer.EvaluatorProcessKey ||
                children.Contains(launch.ParentProcessKey) || c.CompilerSha256 != Value("compilerSha256"))
                throw Invalid("compiler launch");
            Require("compiler", c.CompilerSha256, id);
            Require("probe", c.ProbeSha256, id);
            Require("project", Value("projectSha256"), id);
            Require("assets", Value("assetsSha256"), id);
            Require("response", launch.ResponseSha256, id);
            Require("targetReceipt", launch.TargetInputReceiptSha256, id);
            Require("observation", Value("observationSha256"), id);
            Require("launchLog", Value("cscLogSha256"), id);
            Require("generatedReceipt", null, id);
        }
        if (launches.Count != 0 || raw.Count != 0) throw Invalid("unexpected execution records");
        CheckObserverInventory(closure, observer, i);
        var finishedUtc = DateTimeOffset.UtcNow;
        if (finishedUtc < openedUtc || finishedUtc >= c.EndUtc ||
            System.Diagnostics.Stopwatch.GetElapsedTime(reviewStart) >= c.EndUtc - openedUtc)
            throw Invalid("expired challenge or clock rollback");
    }

    private static void CheckObserverInventory(JsonElement closure, Observer observer, Interval interval)
    {
        static InvalidDataException Invalid() => new("Unpinned or incomplete HB observer inventory.");
        static string PathOf(JsonElement row) => row.GetProperty("path").GetString() ?? throw Invalid();
        static string Digest(JsonElement row) => row.GetProperty("sha256").GetString() ?? throw Invalid();
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var files = closure.GetProperty("files").EnumerateArray().ToDictionary(PathOf, Digest, comparer);
        var directories = closure.GetProperty("directoryMembership").EnumerateArray().ToDictionary(PathOf, Digest, comparer);
        var ancestors = closure.GetProperty("ancestorProbes").EnumerateArray()
            .ToDictionary(PathOf, x => x.GetProperty("exists").GetBoolean(), comparer);
        var images = observer.LoadedImages.ToHashSet(comparer);
        var runtime = closure.GetProperty("runtime");
        if (images.Count != observer.LoadedImages.Length || images.Any(path => !files.ContainsKey(path)) ||
            !images.Contains(runtime.GetProperty("processPath").GetString()!) ||
            runtime.GetProperty("assemblies").EnumerateArray().Any(a =>
                !images.Contains(PathOf(a)) || files[PathOf(a)] != Digest(a)))
            throw Invalid();
        long sequence = -1;
        var previous = interval.EvaluationStartedUtc;
        var enumerated = new HashSet<string>(comparer);
        foreach (var probe in observer.Probes)
        {
            if (probe is null || probe.ProcessKey != observer.EvaluatorProcessKey || probe.Sequence <= sequence ||
                probe.TimestampUtc.Offset != TimeSpan.Zero || probe.TimestampUtc < previous ||
                probe.TimestampUtc > interval.EvaluationFinishedUtc || probe.Path.Length is < 1 or > 32767 ||
                !Path.IsPathFullyQualified(probe.Path) || probe.Path.Any(char.IsControl) ||
                Path.GetFullPath(probe.Path) != probe.Path) throw Invalid();
            sequence = probe.Sequence;
            previous = probe.TimestampUtc;
            switch (probe.Operation, probe.Result)
            {
                case ("Open", "Missing") when probe.Sha256 is null && !files.ContainsKey(probe.Path) &&
                    !directories.ContainsKey(probe.Path):
                case ("Open", "Present") when files.TryGetValue(probe.Path, out var pin) && probe.Sha256 == pin:
                    if (ancestors.Remove(probe.Path, out bool exists) && exists != (probe.Result == "Present"))
                        throw Invalid();
                    break;
                case ("Enumerate", "Present") when directories.TryGetValue(probe.Path, out var directory) &&
                    probe.Sha256 == directory:
                    enumerated.Add(probe.Path);
                    break;
                default: throw Invalid();
            }
        }
        if (ancestors.Count != 0 || directories.Count == 0 || enumerated.Count != directories.Count) throw Invalid();
    }
}
