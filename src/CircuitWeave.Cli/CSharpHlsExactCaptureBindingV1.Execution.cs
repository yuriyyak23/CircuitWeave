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
                out uint number) && number.ToString(System.Globalization.CultureInfo.InvariantCulture) == part);

    private sealed record Deployment(string AssemblyFullName, Guid AssemblyMvid, string AssemblySha256,
        string RuntimeVersion, string ProcessArchitecture, string CoreLibSha256, string ProcessImageSha256);
    private sealed record Challenge(string BuildRunId, string NonceSha256, DateTimeOffset StartUtc,
        DateTimeOffset EndUtc, string ExecutorSha256, string ProbeSha256, string CompilerSha256,
        string ObserverKeySha256, string EnvironmentSha256, string BaselineSha256, string Owner,
        string SourceRoot, Deployment Deployment);
    private sealed record Interval(DateTimeOffset ObservationStartedUtc, DateTimeOffset EvaluationStartedUtc,
        DateTimeOffset EvaluationFinishedUtc, DateTimeOffset ObservationFinishedUtc, string FileSystemTraceSha256,
        string RuntimeTraceSha256, string ObserverIntervalSha256, string IsolationReceiptSha256,
        string SourceObservationSha256, string? GeneratorRequestPinsSha256)
    {
        public string? CompilerWitnessSha256 { get; init; }
        public string? CompilerWitnessKeySha256 { get; init; }
    }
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
    private static void ReviewExecution(Dictionary<string, string> options, byte[] report, byte[] graph, string? snapshot, CSharpHlsSnapshotV1 authenticatedSnapshot)
    {
        static InvalidDataException Invalid(string scope) => new("HB execution evidence mismatch: " + scope);
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static T Parse<T>(byte[] bytes) where T : class =>
            JsonSerializer.Deserialize<T>(bytes, ObserverJson) ?? throw Invalid("missing document");
        long reviewStart = System.Diagnostics.Stopwatch.GetTimestamp();
        DateTimeOffset openedUtc = DateTimeOffset.UtcNow;
        byte[] bytes = ReadPinned(options["--execution-evidence"], options["--execution-evidence-sha256"],
            1024 * 1024, "execution statement");
        byte[] key = ReadPinned(options["--observer-public-key"], options["--observer-public-key-sha256"],
            1024, "observer key");
        byte[] signature = ReadBounded(options["--observer-signature"], 64, "observer signature");
        using ECDsa verifier = ECDsa.Create();
        verifier.ImportSubjectPublicKeyInfo(key, out int consumed);
        if (consumed != key.Length || signature.Length != 64 ||
            verifier.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7" ||
            !verifier.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(key) ||
            !verifier.VerifyData(bytes, signature, HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw Invalid("observer signature");
        // Select the strict reader from independent host options. No fallback
        // between versions and no nonce consumption or policy promotion here.
        Statement statement;
        bool scoped = options.ContainsKey("--observer-attempt-id");
        if (scoped)
        {
            ScopedStatement signed = Parse<ScopedStatement>(bytes);
            if (signed.IsolationReceiptSchema != "hardwarebridge/isolation-receipt/v1" ||
                signed.Scope is not { } scope || !Guid.TryParseExact(options["--observer-attempt-id"], "D", out Guid attempt) ||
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
        Challenge c = statement.Challenge;
        Interval i = statement.Interval;
        JsonElement binding = statement.Binding;
        bool witnessed = scoped && statement.Schema == "hardwarebridge/execution-evidence/v4";
        bool inventory = witnessed || scoped && statement.Schema == "hardwarebridge/execution-evidence/v3";
        if (witnessed != options.ContainsKey("--compiler-witness-key-sha256") ||
            witnessed != (i.CompilerWitnessSha256 is not null) || witnessed != (i.CompilerWitnessKeySha256 is not null))
            throw Invalid("compiler witness profile");
        if ((!inventory && statement.Schema != (scoped ? "hardwarebridge/execution-evidence/v2" : "hardwarebridge/execution-evidence/v1")) ||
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
        using JsonDocument evaluated = JsonDocument.Parse(graph);
        JsonElement closure = evaluated.RootElement.GetProperty("sdkImportClosure");
        if (closure.GetProperty("environmentSha256").GetString() != c.EnvironmentSha256)
            throw Invalid("evaluation environment");
        var targetPins = closure.TryGetProperty("evaluationEvidence", out _)
            ? closure.GetProperty("files").EnumerateArray().ToDictionary(
                file => file.GetProperty("path").GetString()!, StringComparer.Ordinal)
            : null;
        JsonElement[] nodes = binding.GetProperty("nodes").EnumerateArray().ToArray();
        string[] keys = nodes.Select(n => n.GetProperty("nodeKey").GetString()!).ToArray();
        // HB emits targetArtifact only on first use, including across launches.
        // Consume in writer order so a later row cannot satisfy an earlier receipt.
        Dictionary<string, long> sizes = new Dictionary<string, long>(StringComparer.Ordinal);
        byte[] rawBuffer = new byte[65536];
        int cursor = 0;
        long total = 0;
        const int MiB = 1024 * 1024;
        string Artifact(string digest) => ResolveEvidencePath(options["--evidence-root"], digest);
        long Require(string role, string? pin, string? node = null, int limit = 256)
        {
            if (cursor >= statement.Raw.Length || statement.Raw[cursor++] is not { } row ||
                row.NodeKey != node || row.Role != role || !Pin(row.Sha256) ||
                pin is not null && row.Sha256 != pin || row.ByteLength < 1 || row.ByteLength > limit * MiB)
                throw Invalid(role);
            if (sizes.TryAdd(row.Sha256, row.ByteLength))
            {
                if ((total += row.ByteLength) > 1024L * MiB) throw Invalid("raw byte budget");
                if (scoped)
                {
                    using FileStream stream = new FileStream(Artifact(row.Sha256), FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (stream.Length != row.ByteLength) throw Invalid("raw length for " + role);
                    using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    for (long remaining = row.ByteLength; remaining > 0;)
                    {
                        Span<byte> block = rawBuffer.AsSpan(0, (int)Math.Min(remaining, rawBuffer.Length));
                        stream.ReadExactly(block);
                        hash.AppendData(block);
                        remaining -= block.Length;
                    }
                    if (stream.ReadByte() != -1 || stream.Length != row.ByteLength ||
                        Convert.ToHexStringLower(hash.GetHashAndReset()) != row.Sha256)
                        throw Invalid("raw bytes for " + role);
                }
            }
            else if (sizes[row.Sha256] != row.ByteLength) throw Invalid("inconsistent raw length");
            return row.ByteLength;
        }
        T Document<T>(string option, string role, string pin, int limit) where T : class
        {
            long length = Require(role, pin);
            byte[] data = ReadPinned(options[option], pin, limit, role);
            if (data.Length != length) throw Invalid(role);
            return Parse<T>(data);
        }
        string Field(string name) => binding.GetProperty(name).GetString() ?? throw Invalid(name);
        string manifest = Field("runManifestSha256");
        Observer observer = Document<Observer>("--observer-interval", "observerInterval", i.ObserverIntervalSha256, 16 * MiB);
        Require("executor", c.ExecutorSha256);
        Require("runManifest", manifest, limit: 16);
        Require("sdkInputManifest", Field("manifestSha256"), limit: 2);
        Require("capture", Field("captureSha256"));
        Require("fileSystemTrace", i.FileSystemTraceSha256);
        Require("runtimeTrace", i.RuntimeTraceSha256, limit: 64);
        KernelReplay? kernel = null;
        byte[]? witnessRuntime = null;
        if (inventory && targetPins is null) throw Invalid("v3 requires evaluation evidence");
        if (scoped && targetPins is not null)
        {
            byte[] filesTrace = ReadPinned(Artifact(i.FileSystemTraceSha256), i.FileSystemTraceSha256, 256 * MiB, "ETW files");
            byte[] runtimeTrace = ReadPinned(Artifact(i.RuntimeTraceSha256), i.RuntimeTraceSha256, 64 * MiB, "ETW runtime");
            if (witnessed) witnessRuntime = runtimeTrace;
            kernel = ReviewKernelTraces(filesTrace, runtimeTrace, observer, i, options["--observer-attempt-id"], options["--observer-appcontainer-sid"], c.CompilerSha256);
        }
        Isolation receipt = Document<Isolation>("--isolation-receipt", "isolationReceipt", i.IsolationReceiptSha256, 4 * MiB);
        Observation source = Document<Observation>("--source-observation", "sourceObservation", i.SourceObservationSha256, 4 * MiB);
        if (i.GeneratorRequestPinsSha256 != options.GetValueOrDefault("--generator-request-pins-sha256")?.ToLowerInvariant())
            throw Invalid("generator request inventory");
        if (i.GeneratorRequestPinsSha256 is { } generator) Require("generatorRequestPins", generator, limit: 32);
        CompilerWitnessReader? witness = null;
        if (witnessed)
        {
            string keyPin = options["--compiler-witness-key-sha256"];
            string digest = i.CompilerWitnessSha256!;
            if (!Pin(digest) || !Pin(keyPin) || keyPin != i.CompilerWitnessKeySha256 ||
                keyPin == options.GetValueOrDefault("--generator-attestation-public-key-sha256")?.ToLowerInvariant())
                throw Invalid("independent compiler witness pins");
            Require("compilerWitness", digest, limit: 16);
            witness = new CompilerWitnessReader(ReadPinned(Artifact(digest), digest, 16 * MiB, "compiler witness"),
                keyPin, c.ObserverKeySha256, Guid.Parse(options["--observer-attempt-id"]), c.NonceSha256,
                c.BuildRunId, c.CompilerSha256);
            witness.ReviewEvents(witnessRuntime ?? throw Invalid("missing witness runtime"));
        }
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
        Dictionary<string, Launch> launches = observer.Nodes.ToDictionary(n => n.NodeKey, StringComparer.Ordinal);
        HashSet<ulong> children = observer.Nodes.Select(n => n.ChildProcessKey).ToHashSet();
        if (children.Count != nodes.Length || children.Contains(0) || children.Contains(observer.EvaluatorProcessKey))
            throw Invalid("process coverage");
        string? probePath = null;
        bool? hasLocalCapture = null;
        foreach (JsonElement node in nodes)
        {
            string Value(string name) => node.GetProperty(name).GetString() ?? throw Invalid(name);
            string id = Value("nodeKey");
            if (!launches.Remove(id, out Launch? launch) || launch.LaunchRunId != Value("launchRunId") ||
                launch.ResponseSha256 != Value("responseSha256") ||
                launch.TargetInputReceiptSha256 != Value("targetInputReceiptSha256") ||
                launch.ParentProcessKey == 0 || launch.ParentProcessKey == observer.EvaluatorProcessKey ||
                children.Contains(launch.ParentProcessKey) || c.CompilerSha256 != Value("compilerSha256"))
                throw Invalid("compiler launch");
            Require("probe", c.ProbeSha256, id, 128);
            Require("compiler", c.CompilerSha256, id);
            Require("project", Value("projectSha256"), id, 32);
            Require("assets", Value("assetsSha256"), id, 128);
            long responseLength = Require("response", launch.ResponseSha256, id, 2);
            string targetPin = launch.TargetInputReceiptSha256;
            long targetLength = Require("targetReceipt", targetPin, id, 2);
            long? targetPid = null;
            if (scoped || targetPins is not null || cursor < statement.Raw.Length && statement.Raw[cursor]?.Role == "targetArtifact")
            {
                byte[] target = ReadPinned(Artifact(targetPin), targetPin, 2 * MiB, "target receipt");
                if (target.LongLength != targetLength) throw Invalid("target receipt length");
                using JsonDocument document = JsonDocument.Parse(target, new JsonDocumentOptions { AllowDuplicateProperties = false });
                void CheckArtifact(JsonElement item, string? expected = null, bool compilerInput = false)
                {
                    string? digest = item.GetProperty("sha256").GetString();
                    if (digest is null || !Pin(digest) || expected is not null && expected != digest)
                        throw Invalid("target artifact pin");
                    if (!sizes.TryGetValue(digest, out long length))
                        length = Require("targetArtifact", digest, id, 128);
                    if (length != item.GetProperty("byteLength").GetInt64()) throw Invalid("target artifact length");
                    if (compilerInput && targetPins is not null &&
                        (!targetPins.TryGetValue(item.GetProperty("fullPath").GetString()!, out JsonElement input) ||
                         input.GetProperty("sha256").GetString() != digest || input.GetProperty("byteLength").GetInt64() != length))
                        throw Invalid("target input outside the pinned SDK inventory");
                }
                JsonElement boundary = document.RootElement;
                string? schema = boundary.GetProperty("schema").GetString();
                JsonElement invocation = boundary.GetProperty("cscInvocation");
                targetPid = invocation.GetProperty("pid").GetInt64();
                bool sdkMatches = closure.GetProperty("nodes").EnumerateArray()
                    .Any(n => n.GetProperty("path").GetString() == boundary.GetProperty("project").GetProperty("path").GetString() &&
                        n.GetProperty("projectSha256").GetString() == Value("projectSha256") &&
                        n.GetProperty("projectAssets").GetProperty("path").GetString() == boundary.GetProperty("projectAssets").GetProperty("path").GetString() &&
                        n.GetProperty("projectAssets").GetProperty("sha256").GetString() == Value("assetsSha256") &&
                        n.GetProperty("sdkVersion").GetString() == boundary.GetProperty("sdkVersion").GetString() &&
                        n.GetProperty("targetFramework").GetString() == boundary.GetProperty("targetFramework").GetString() &&
                        n.GetProperty("configuration").GetString() == boundary.GetProperty("configuration").GetString());
                if (schema is not ("circuitweave.csharp-hls-csc-target-input-capture/v1" or "circuitweave.csharp-hls-csc-target-input-capture/v2") ||
                    boundary.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                    boundary.GetProperty("admission").GetString() != "NotAdmitted" ||
                    boundary.GetProperty("captureBoundary").GetString() != "same-build-invocation" ||
                    boundary.GetProperty("runId").GetString() != c.BuildRunId || boundary.GetProperty("nodeKey").GetString() != id ||
                    !sdkMatches ||
                    invocation.GetProperty("nodeKey").GetString() != id || targetPid <= 0 ||
                    invocation.GetProperty("childExitCode").GetInt32() != 0 ||
                    invocation.GetProperty("responseSha256").GetString() != launch.ResponseSha256 ||
                    boundary.GetProperty("producerIdentity").GetProperty("id").GetString() != "hardwarebridge.csc-launch-probe/v1" ||
                    boundary.GetProperty("producerIdentity").GetProperty("sha256").GetString() != c.ProbeSha256)
                    throw Invalid("target receipt identity");
                ValidateTargetPhases(boundary, invocation, schema == "circuitweave.csharp-hls-csc-target-input-capture/v2");
                CheckArtifact(boundary.GetProperty("producerIdentity"));
                CheckArtifact(boundary.GetProperty("project"), Value("projectSha256"));
                CheckArtifact(boundary.GetProperty("projectAssets"), Value("assetsSha256"));
                foreach (JsonElement phase in boundary.GetProperty("targets").EnumerateArray())
                    foreach (JsonElement item in phase.GetProperty("items").EnumerateArray()) CheckArtifact(item, compilerInput: true);
                foreach (JsonElement analyzer in boundary.GetProperty("cscInvocation").GetProperty("analyzerRoots").EnumerateArray())
                    CheckArtifact(analyzer, compilerInput: true);
            }
            string observationPin = Value("observationSha256");
            long observationLength = Require("observation", observationPin, id, 2);
            string? imagePath = null;
            JsonElement observedInputs = default;
            JsonElement observedProcess = default;
            JsonElement witnessObservation = default;
            if (scoped)
            {
                byte[] observation = ReadPinned(Artifact(observationPin), observationPin, 2 * MiB, "Csc file observation");
                if (observation.LongLength != observationLength) throw Invalid("observation length");
                using JsonDocument document = JsonDocument.Parse(observation, new JsonDocumentOptions { AllowDuplicateProperties = false });
                JsonElement observed = document.RootElement;
                if (witnessed) witnessObservation = observed.Clone();
                if (inventory) observedInputs = observed.GetProperty("inputs").Clone();
                JsonElement run = observed.GetProperty("run");
                JsonElement child = observed.GetProperty("child");
                if (inventory)
                {
                    observedProcess = child.Clone();
                    var sample = kernel!.Samples[launch.ChildProcessKey];
                    JsonElement parent = observed.GetProperty("parent");
                    if (parent.GetProperty("pid").GetInt32() != sample.ParentPid ||
                        parent.GetProperty("creationFileTimeUtc").GetInt64() != sample.ParentCreated ||
                        child.GetProperty("pid").GetInt32() != sample.ChildPid ||
                        child.GetProperty("parentPid").GetInt32() != sample.ParentPid ||
                        child.GetProperty("creationFileTimeUtc").GetInt64() != sample.ChildCreated ||
                        !string.Equals(child.GetProperty("imagePath").GetString(), sample.Image, StringComparison.OrdinalIgnoreCase))
                        throw Invalid("ETW compiler identity");
                }
                imagePath = child.GetProperty("imagePath").GetString();
                if (observed.GetProperty("schema").GetString() != "circuitweave.csharp-hls-csc-fileio-etw-observation/v2" ||
                    observed.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                    observed.GetProperty("admission").GetString() != "NotAdmitted" ||
                    observed.GetProperty("status").GetString() != "CandidateOnly" ||
                    observed.GetProperty("cscConsumption").GetString() != "NotEstablished" ||
                    observed.GetProperty("bytesReturnedIdentity").GetString() != "NotEstablishedByETW" ||
                    observed.GetProperty("collectorAuthentication").GetString() != "NotEstablished" ||
                    run.GetProperty("runId").GetString() != c.BuildRunId ||
                    run.GetProperty("manifestSha256").GetString() != manifest ||
                    run.GetProperty("projectNodeId").GetString() != id ||
                    run.GetProperty("projectCaptureSha256").GetString() != Field("captureSha256") ||
                    run.GetProperty("cscInputsSha256").GetString() != Value("cscInputsSha256") ||
                    run.GetProperty("responseSha256").GetString() != launch.ResponseSha256 ||
                    observed.GetProperty("parent").GetProperty("processKey").GetUInt64() != launch.ParentProcessKey ||
                    child.GetProperty("parentProcessKey").GetUInt64() != launch.ParentProcessKey ||
                    child.GetProperty("processKey").GetUInt64() != launch.ChildProcessKey ||
                    child.GetProperty("imageSha256").GetString() != c.CompilerSha256 ||
                    child.GetProperty("exitCode").GetInt32() != 0 ||
                    string.IsNullOrWhiteSpace(imagePath) || !Path.IsPathFullyQualified(imagePath))
                    throw Invalid("Csc file observation binding");
            }
            if (cursor >= statement.Raw.Length || statement.Raw[cursor] is not { } generated)
                throw Invalid("generated receipt");
            long generatedLength = Require("generatedReceipt", generated.Sha256, id, 32);
            string logPin = Value("cscLogSha256");
            long logLength = Require("launchLog", logPin, id, 4);
            if (!scoped) continue;
            byte[] receiptBytes = ReadPinned(Artifact(generated.Sha256), generated.Sha256, 32 * MiB, "generated receipt");
            if (receiptBytes.LongLength != generatedLength) throw Invalid("generated receipt length");
            using JsonDocument receiptDoc = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            JsonElement generatedReceipt = receiptDoc.RootElement;
            if (inventory)
            {
                if (observedProcess.GetProperty("pid").GetInt32() != generatedReceipt.GetProperty("childPid").GetInt32() ||
                    observedProcess.GetProperty("parentPid").GetInt32() != generatedReceipt.GetProperty("probePid").GetInt32())
                    throw Invalid("generated receipt process pair");
                witness?.Match(id, launch.ResponseSha256, witnessObservation, generatedReceipt);
                CheckGeneratedOutputs(authenticatedSnapshot, node, generatedReceipt, observedInputs, witness);
            }
            JsonElement arguments = generatedReceipt.GetProperty("arguments");
            if (arguments.ValueKind != JsonValueKind.Array || arguments.GetArrayLength() > 8194)
                throw Invalid("generated receipt arguments");
            string[] argv = arguments.EnumerateArray().Select(arg => arg.GetString() ?? throw Invalid("generated argument")).ToArray();
            if (argv.Any(arg => arg.Length > 32767 || arg.Contains('\0')) ||
                Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(argv))) !=
                    generatedReceipt.GetProperty("argvSha256").GetString())
                throw Invalid("generated receipt argv digest");
            if (generatedReceipt.GetProperty("schema").GetString() != "hybridcpu.csc-generated-output-capture/v1" ||
                generatedReceipt.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                generatedReceipt.GetProperty("admission").GetString() != "NotAdmitted" ||
                generatedReceipt.GetProperty("childExitCode").GetInt32() != 0 ||
                generatedReceipt.GetProperty("executablePath").GetString() != imagePath ||
                generatedReceipt.GetProperty("executableSha256").GetString() != c.CompilerSha256 ||
                generatedReceipt.GetProperty("responseSha256").GetString() != launch.ResponseSha256)
                throw Invalid("generated receipt launch identity");
            byte[] log = ReadPinned(Artifact(logPin), logPin, 4 * MiB, "launch log");
            if (log.LongLength != logLength) throw Invalid("launch log length");
            using StringReader lines = new StringReader(new UTF8Encoding(false, true).GetString(log));
            JsonElement compilerLaunch = default;
            DateTimeOffset previous = i.EvaluationFinishedUtc;
            for (int line = 0; line < 3; line++)
            {
                using JsonDocument entry = JsonDocument.Parse(lines.ReadLine() ?? throw Invalid("short launch log"),
                    new JsonDocumentOptions { AllowDuplicateProperties = false });
                JsonElement record = entry.RootElement;
                if (line == 0 && kernel is not null) compilerLaunch = record.Clone();
                string kind = line switch { 0 => "launch", 1 => "response-snapshot", _ => "result" };
                if (record.GetProperty("schema").GetString() != "hybridcpu.csc-launch-probe/v1" ||
                    record.GetProperty("record").GetString() != kind ||
                    record.GetProperty("runId").GetString() != launch.LaunchRunId)
                    throw Invalid("launch log schema, order or run");
                if (line > 0 && (record.GetProperty("responseSha256").GetString() != launch.ResponseSha256 ||
                    record.GetProperty("responseBytes").GetInt64() != responseLength) ||
                    line == 1 && !record.GetProperty("sourceHeldReadOnlyUntilChildExit").GetBoolean())
                    throw Invalid("launch response snapshot");
                DateTimeOffset timestamp = record.GetProperty("timestampUtc").GetDateTimeOffset();
                if (timestamp.Offset != TimeSpan.Zero || timestamp < previous || timestamp > i.ObservationFinishedUtc)
                    throw Invalid("launch timestamp");
                DateTimeOffset previousRecord = previous;
                previous = timestamp;
                if (line == 0 && (record.GetProperty("nodeKey").GetString() != id ||
                    record.GetProperty("buildRunId").GetString() != c.BuildRunId ||
                    record.GetProperty("probePid").GetInt64() != generatedReceipt.GetProperty("probePid").GetInt64() ||
                    record.GetProperty("probeSha256").GetString() != c.ProbeSha256 ||
                    record.GetProperty("targetExecutableSha256").GetString() != c.CompilerSha256 ||
                    record.GetProperty("expectedExecutableSha256").GetString() != c.CompilerSha256 ||
                    !record.GetProperty("targetPathPinMatched").GetBoolean() ||
                    !record.GetProperty("targetHashPinMatched").GetBoolean() ||
                    !record.GetProperty("targetInputCaptureEnabled").GetBoolean() ||
                    record.GetProperty("targetExecutablePath").GetString() != imagePath ||
                    record.GetProperty("stdio").GetString() != "no-inherited-handles" ||
                    record.GetProperty("environment").GetString() != "allowlist-private-temp"))
                    throw Invalid("launch isolation");
                if (line != 2) continue;
                bool captured = record.TryGetProperty("compilerWitnessNodeSha256", out var localNode);
                hasLocalCapture ??= captured;
                if (captured != hasLocalCapture) throw Invalid("mixed HC launch evidence");
                if (captured)
                {
                    if (witness is null || kernel is null || targetPins is null || imagePath is null)
                        throw Invalid("HC node requires signed v4 evidence");
                    int nodeLength = witness.CheckLaunchDigest(localNode.GetString());
                    CheckWitnessAccess(kernel, launch, compilerLaunch, imagePath, targetPins, witness, nodeLength);
                }
                if (kernel is not null)
                {
                    string verified = record.GetProperty("verifiedProbePath").GetString() ?? throw Invalid("probe path");
                    probePath ??= verified;
                    KernelProcess childProcess = kernel.Processes[launch.ChildProcessKey];
                    KernelSample live = kernel.Samples[launch.ChildProcessKey];
                    if (live.ParentPid != compilerLaunch.GetProperty("probePid").GetInt32() ||
                        live.ParentCreated != compilerLaunch.GetProperty("probeCreationFileTimeUtc").GetInt64() ||
                        live.ChildPid != record.GetProperty("childPid").GetInt32() ||
                        live.ChildCreated != record.GetProperty("childCreationFileTimeUtc").GetInt64() ||
                        !string.Equals(probePath, verified, StringComparison.OrdinalIgnoreCase) ||
                        !kernel.Images[launch.ParentProcessKey].Any(image => image.Time <= childProcess.Start &&
                            string.Equals(image.Path, verified, StringComparison.OrdinalIgnoreCase)) ||
                        live.ChildCreated < previousRecord.ToFileTime() || live.SeenUtc > timestamp)
                        throw Invalid("live compiler launch or probe image");
                }
                if (inventory)
                {
                    string inputsPin = Value("cscInputsSha256");
                    Require("cscInputs", inputsPin, id, 16);
                    CheckCompilerInputs(observedInputs, compilerLaunch, record, argv, launch,
                        ReadPinned(Artifact(inputsPin), inputsPin, 16 * MiB, "Csc input capture"),
                        ReadPinned(Artifact(launch.ResponseSha256), launch.ResponseSha256, 2 * MiB, "response"),
                        kernel!, (digest, length) => Require("compilerInput", digest, id, 64) == length);
                }
                if (record.GetProperty("status").GetString() != "Exited" ||
                    !record.GetProperty("childStarted").GetBoolean() ||
                    record.GetProperty("childPid").GetInt64() != generatedReceipt.GetProperty("childPid").GetInt64() ||
                    targetPid is not null && record.GetProperty("childPid").GetInt64() != targetPid ||
                    record.GetProperty("targetInputCaptureStatus").GetString() != "Captured" ||
                    record.GetProperty("targetInputCaptureSha256").GetString() != targetPin ||
                    record.GetProperty("compilerOutputCaptureStatus").GetString() != "Captured" ||
                    record.GetProperty("generatedOutputCaptureStatus").GetString() != "Captured" ||
                    record.GetProperty("generatedOutputReceiptSha256").GetString() != generated.Sha256 ||
                    record.GetProperty("childExitCode").GetInt32() != 0 ||
                    record.GetProperty("verifiedAppContainerSid").GetString() != options["--observer-appcontainer-sid"] ||
                    !record.GetProperty("childProcessTreeExitConfirmed").GetBoolean())
                    throw Invalid("scoped compiler completion");
                JsonElement files = generatedReceipt.GetProperty("files");
                JsonElement pins = record.GetProperty("generatedOutputPins");
                if (files.GetArrayLength() != pins.GetArrayLength()) throw Invalid("generated output count");
                int index = 0;
                HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement file in files.EnumerateArray())
                {
                    JsonElement item = pins[index++];
                    string? path = item.GetProperty("path").GetString();
                    string? digest = item.GetProperty("sha256").GetString();
                    long length = item.GetProperty("bytes").GetInt64();
                    if (string.IsNullOrWhiteSpace(path) || !IsPortableArtifactPath(path) || !paths.Add(path) ||
                        file.GetProperty("path").GetString()?.Replace('\\', '/') != path ||
                        length < 0 || file.GetProperty("bytes").GetInt64() != length ||
                        digest is null || !Pin(digest) || file.GetProperty("sha256").GetString() != digest)
                        throw Invalid("generated file inventory");
                }
                HashSet<string> roles = new HashSet<string>(StringComparer.Ordinal);
                JsonElement outputs = record.GetProperty("compilerOutputPins");
                if (outputs.GetArrayLength() is < 1 or > 2) throw Invalid("compiler output count");
                int ordinal = 0;
                string? previousOutput = null;
                foreach (JsonElement output in outputs.EnumerateArray())
                {
                    string? role = output.GetProperty("role").GetString();
                    string? path = output.GetProperty("path").GetString();
                    if (output.EnumerateObject().Count() != 4 || role is not ("out" or "refout") ||
                        !roles.Add(role) || string.IsNullOrWhiteSpace(path) || !IsPortableArtifactPath(path) || !paths.Add(path) ||
                        string.CompareOrdinal(previousOutput, path) >= 0)
                        throw Invalid("compiler output identity");
                    previousOutput = path;
                    string digest = output.GetProperty("sha256").GetString() ?? throw Invalid("output digest");
                    if (output.GetProperty("bytes").GetInt64() <= 0 ||
                        Require(ordinal++ == 0 ? "compilerOutput0" : "compilerOutput1", digest, id, 128) !=
                        output.GetProperty("bytes").GetInt64()) throw Invalid("compiler output length");
                }
                if (!roles.Contains("out")) throw Invalid("missing compiler assembly");
            }
            if (lines.ReadLine() is not null) throw Invalid("extra launch records");
        }
        witness?.Finish();
        if (launches.Count != 0 || cursor != statement.Raw.Length) throw Invalid("unexpected execution records");
        CheckObserverInventory(closure, observer, i);
        DateTimeOffset finishedUtc = DateTimeOffset.UtcNow;
        if (finishedUtc < openedUtc || finishedUtc >= c.EndUtc ||
            System.Diagnostics.Stopwatch.GetElapsedTime(reviewStart) >= c.EndUtc - openedUtc)
            throw Invalid("expired challenge or clock rollback");
    }

    private static void ValidateTargetPhases(JsonElement boundary, JsonElement invocation, bool crosswalkRequired)
    {
        static InvalidDataException Invalid() => new("HB execution evidence mismatch: target phases or analyzer inventory");
        static string Text(JsonElement row, string name) => row.GetProperty(name).GetString() ?? throw Invalid();
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        static string PathKey(string path)
        {
            if (!Path.IsPathFullyQualified(path) || path.Any(char.IsControl)) throw Invalid();
            return Path.GetFullPath(path);
        }
        HashSet<string> names = new(StringComparer.Ordinal);
        Dictionary<string, JsonElement> final = new(comparer);
        int sequence = 0, items = 0;
        foreach (JsonElement phase in boundary.GetProperty("targets").EnumerateArray())
        {
            string name = Text(phase, "name");
            if (name is not ("ResolveTargetingPackAssets" or "ResolveLockFileAnalyzers" or "BeforeCoreCompile") ||
                phase.GetProperty("startSequence").GetInt64() != ++sequence ||
                phase.GetProperty("completionSequence").GetInt64() != ++sequence ||
                (name == "BeforeCoreCompile") != (sequence == 6) || !names.Add(name) ||
                Text(phase, "result") != "Success" || phase.GetProperty("exitCode").GetInt32() != 0 ||
                !phase.GetProperty("outputsComplete").GetBoolean()) throw Invalid();
            foreach (JsonElement item in phase.GetProperty("items").EnumerateArray())
            {
                string kind = Text(item, "itemKind");
                if (++items > 512 || kind is not ("Analyzer" or "AnalyzerDependency")) throw Invalid();
                if (name == "BeforeCoreCompile" && kind == "Analyzer" &&
                    !final.TryAdd(PathKey(Text(item, "fullPath")), item)) throw Invalid();
            }
        }
        if (sequence != (crosswalkRequired ? 6 : 4) || !names.Contains("ResolveTargetingPackAssets") ||
            !names.Contains("ResolveLockFileAnalyzers") || crosswalkRequired && items == 0 ||
            invocation.GetProperty("startSequence").GetInt64() != sequence + 1) throw Invalid();
        JsonElement roots = invocation.GetProperty("analyzerRoots");
        int count = roots.GetArrayLength();
        if (count is < 1 or > 512 || invocation.GetProperty("analyzerRootCount").GetInt32() != count) throw Invalid();
        if (!crosswalkRequired) return;
        JsonElement crosswalk = boundary.GetProperty("analyzerRootCrosswalk");
        if (Text(crosswalk, "schema") != "circuitweave.hardwarebridge.csc-final-analyzer-root-crosswalk/v1" ||
            Text(crosswalk, "qualification") != "DiagnosticOnly" || Text(crosswalk, "admission") != "NotAdmitted" ||
            Text(crosswalk, "coverage") != "Complete" || Text(crosswalk, "dependencyClosure") != "NotEstablished" ||
            crosswalk.GetProperty("sdkClosureComplete").GetBoolean() ||
            crosswalk.GetProperty("cscAnalyzerRootCount").GetInt32() != count ||
            crosswalk.GetProperty("finalAnalyzerItemCount").GetInt32() != count ||
            crosswalk.GetProperty("matchedRootCount").GetInt32() != count ||
            crosswalk.GetProperty("missingRootCount").GetInt32() != 0 ||
            crosswalk.GetProperty("extraFinalAnalyzerItemCount").GetInt32() != 0 ||
            crosswalk.GetProperty("rows").GetArrayLength() != count) throw Invalid();
        int index = 0;
        foreach (JsonElement root in roots.EnumerateArray())
        {
            string path = Text(root, "fullPath");
            JsonElement row = crosswalk.GetProperty("rows")[index++];
            if (!final.Remove(PathKey(path), out JsonElement item) ||
                item.GetProperty("byteLength").GetInt64() != root.GetProperty("byteLength").GetInt64() ||
                Text(item, "sha256") != Text(root, "sha256") || Text(row, "status") != "Complete" ||
                row.GetProperty("finalAnalyzerItemMatchCount").GetInt32() != 1 || Text(row, "cscRootPath") != path ||
                Text(row, "cscRootSha256") != Text(root, "sha256") ||
                row.GetProperty("cscRootByteLength").GetInt64() != root.GetProperty("byteLength").GetInt64() ||
                !JsonElement.DeepEquals(row.GetProperty("finalAnalyzerItem"), item)) throw Invalid();
        }
        if (final.Count != 0) throw Invalid();
    }

    private static void CheckObserverInventory(JsonElement closure, Observer observer, Interval interval)
    {
        static InvalidDataException Invalid() => new("Unpinned or incomplete HB observer inventory.");
        static string PathOf(JsonElement row) => row.GetProperty("path").GetString() ?? throw Invalid();
        static string Digest(JsonElement row) => row.GetProperty("sha256").GetString() ?? throw Invalid();
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        Dictionary<string, string> files = closure.GetProperty("files").EnumerateArray().ToDictionary(PathOf, Digest, comparer);
        Dictionary<string, string> directories = closure.GetProperty("directoryMembership").EnumerateArray().ToDictionary(PathOf, Digest, comparer);
        Dictionary<string, bool> ancestors = closure.GetProperty("ancestorProbes").EnumerateArray()
            .ToDictionary(PathOf, x => x.GetProperty("exists").GetBoolean(), comparer);
        if (closure.TryGetProperty("evaluationEvidence", out JsonElement evidence))
        {
            foreach (JsonElement path in evidence.GetProperty("negativeProbes").EnumerateArray())
                ancestors.TryAdd(path.GetString()!, false);
            foreach (JsonElement node in closure.GetProperty("nodes").EnumerateArray())
            {
                ancestors.TryAdd(PathOf(node), true);
                foreach (JsonElement import in node.GetProperty("imports").EnumerateArray())
                    ancestors.TryAdd(PathOf(import), true);
                if (node.GetProperty("projectAssets") is { ValueKind: JsonValueKind.Object } assets)
                    ancestors.TryAdd(PathOf(assets), true);
                foreach (JsonElement package in node.GetProperty("observations").GetProperty("packages").EnumerateArray())
                    ancestors.TryAdd(package.GetProperty("archivePath").GetString()!, true);
            }
        }
        HashSet<string> images = observer.LoadedImages.ToHashSet(comparer);
        JsonElement runtime = closure.GetProperty("runtime");
        if (images.Count != observer.LoadedImages.Length || images.Any(path => !files.ContainsKey(path)) ||
            !images.Contains(runtime.GetProperty("processPath").GetString()!) ||
            runtime.GetProperty("assemblies").EnumerateArray().Any(a =>
                !images.Contains(PathOf(a)) || files[PathOf(a)] != Digest(a)))
            throw Invalid();
        long sequence = -1;
        DateTimeOffset previous = interval.EvaluationStartedUtc;
        HashSet<string> enumerated = new HashSet<string>(comparer);
        foreach (Probe? probe in observer.Probes)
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
                case ("Open", "Present") when files.TryGetValue(probe.Path, out string? pin) && probe.Sha256 == pin:
                case ("Open", "Present") when evidence.ValueKind == JsonValueKind.Object &&
                    !files.ContainsKey(probe.Path) && directories.TryGetValue(probe.Path, out var membership) &&
                    probe.Sha256 == membership:
                    if (ancestors.Remove(probe.Path, out bool exists) && exists != (probe.Result == "Present"))
                        throw Invalid();
                    break;
                case ("Enumerate", "Present") when directories.TryGetValue(probe.Path, out string? directory) &&
                    probe.Sha256 == directory:
                    enumerated.Add(probe.Path);
                    break;
                default: throw Invalid();
            }
        }
        if (ancestors.Count != 0 || directories.Count == 0 || enumerated.Count != directories.Count) throw Invalid();
    }
}
