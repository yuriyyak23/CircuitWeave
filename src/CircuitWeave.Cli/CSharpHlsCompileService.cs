using CircuitWeave.Verification.Scheduling;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Visualization;
using CircuitWeave.ToolBridge;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsCompileInput(string RequestPath, string RequestSha256, string Workspace,
    IReadOnlyDictionary<string, string> Options)
{
    public CSharpHlsRunPolicyRequest? RunPolicy { get; init; }
    internal byte[]? OwnedSchedule { get; init; }
    internal bool UseStreamReceipt { get; init; }
    internal Func<Guid, CancellationToken, Task<bool>>? AuthorizePublicationClaim { get; init; }
}

public sealed record CSharpHlsCompileResponse(CompilerOutcome Outcome, string? Payload, bool StandardError = false,
    PublicationOutcome Publication = PublicationOutcome.NotRun)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public CSharpHlsRunPolicyAssessment? RunPolicyAssessment { get; internal init; }
    // Transport-only. Populated exclusively by the successful publication transaction.
    internal string? CommittedManifestSha256 { get; init; }
    internal CSharpHlsAppliedRunV1.CommittedPins? AppliedRunPins { get; init; }
    internal (Guid Id, string? Predecessor)? UnconfirmedAttempt { get; init; }
    /// <summary>Present only for an admitted scalar-stage-v2 request reaching variant execution.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public CompilerStageResult? StageResult { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public ElasticStageResult? ElasticResult { get; internal init; }
    /// <summary>Unpublished RAM batch prefix and the exact failed HWIR for SDK callers.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public RamVariantBackendException? RamBatchFailure { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public CompilationResult<ClockedCompilationOutcome>? TransitionStage { get; internal init; }
#if BRIDGE_PROJECT_PIN_V1
    [System.Text.Json.Serialization.JsonIgnore]
    public ReopenedProjectIdentity? ReopenedProject { get; internal init; }
    /// <summary>Frozen Host transport. The embedded stage payload retains its original byte identity.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ReopenedStageReceiptV1? ReopenedStage { get; internal init; }
    /// <summary>Exact receipt bytes encoded within the retained run lifetime.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Immutable.ImmutableArray<byte> ReopenedStageBytes { get; internal init; } = [];
    internal DateTimeOffset? ReopenedStageDeadline { get; init; }
#if BRIDGE_PROTECTED_DEPLOYMENT_V1
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public UnconfirmedWorkspaceAdvance? UnconfirmedAdvance { get; internal init; }
#endif
    /// <summary>Revision observed on an atomic reopen conflict. Requires independent approval before retry.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public global::HybridCPU.Compiler.HardwareBridge.CSharpCapture.CoreHlsProjectPinV1? ConflictingProjectPin { get; internal init; }
#endif
}

public sealed partial class CSharpHlsCompileService
{
    private readonly CancellationToken _token;
    private readonly bool _useStreamReceipt;

    private string? _sourceDisplayRoot;
    private string? _temporalUnit;
    internal const string RamCandidatePinFormat = "circuitweave.ram-candidate-review-pin/v1";
    internal const string RamCandidatePinArtifact = "ram-candidate-review-pin";
    private bool _ramCandidatePin;

    private readonly Func<Guid, CancellationToken, Task<bool>>? _authorizePublicationClaim;

    private CSharpHlsCompileService(CancellationToken token, Func<Guid, CancellationToken, Task<bool>>? authorizePublicationClaim, bool useStreamReceipt)
    {
        _token = token;
        _authorizePublicationClaim = authorizePublicationClaim;
        _useStreamReceipt = useStreamReceipt;
    }
    private sealed record CapturedSourceEntry(string Path, string DisplayPath, string AssemblyName,
        CSharpHlsSnapshotFileV1 File);
    private sealed record CapturedGeneratedSourceEntry(string Path, CSharpHlsGeneratedSourceV1 Source);
    private sealed record PinnedProjectNode(CSharpHlsProjectNodeSnapshotV1 Node,
        IReadOnlyList<PinnedProjectNode> Children);
    private sealed record CapturedGeneratorObservation(string? ProjectId,
        CSharpHlsGeneratorObservationV1 Observation);

    internal static byte[] SerializeBoundedReceipt(object receipt)
        => CSharpHlsProducerReceiptContractV1.SerializeBounded(receipt);

    private static bool IsSdkGeneratedSource(string path) =>
        path.StartsWith(CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal) ||
        path.Contains("/" + CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal);

    private IReadOnlyList<CapturedSourceEntry> EnumerateCapturedSources(CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedSourceEntry> result = snapshot.Sources.Select(file => new CapturedSourceEntry(
            file.Path, IsSdkGeneratedSource(file.Path) ? file.Path : SourceDisplayPath(snapshot.SourceRoot, file.Path),
            snapshot.AssemblyName, file)).ToList();
        void Add(PinnedProjectNode node)
        {
            foreach (CSharpHlsSnapshotFileV1 file in node.Node.Sources)
            {
                string path = "project/" + node.Node.ProjectId + "/" + file.Path;
                result.Add(new(path, IsSdkGeneratedSource(file.Path) ? path : SourceDisplayPath(node.Node.SourceRoot, file.Path),
                    node.Node.AssemblyName, file with { Path = path }));
            }
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        return result.OrderBy(entry => entry.Path, StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<CapturedGeneratedSourceEntry> EnumerateGeneratedSources(CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedGeneratedSourceEntry> result = (snapshot.GeneratedSources ?? [])
            .Select(source => new CapturedGeneratedSourceEntry(source.Path, source)).ToList();
        void Add(PinnedProjectNode node)
        {
            foreach (CSharpHlsGeneratedSourceV1 source in node.Node.GeneratedSources ?? [])
                result.Add(new("project/" + node.Node.ProjectId + "/" + source.Path,
                    source with { Path = "project/" + node.Node.ProjectId + "/" + source.Path }));
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        if (result.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Count)
            throw new InvalidDataException("Generated-source paths collide across the captured project graph.");
        return result.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<PinnedProjectNode> PinnedProjectGraph(
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> nodes) => nodes.Select(node =>
            new PinnedProjectNode(node, PinnedProjectGraph(node.ProjectReferences))).ToArray();

    private static IReadOnlyList<CapturedGeneratorObservation> EnumerateGeneratorObservations(
        CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedGeneratorObservation> result = [];
        if (snapshot.GeneratorObservation is { } root) result.Add(new(null, root));
        void Add(PinnedProjectNode node)
        {
            if (node.Node.GeneratorObservation is { } observation)
                result.Add(new(node.Node.ProjectId, observation));
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        return result.OrderBy(row => row.ProjectId, StringComparer.Ordinal).ToArray();
    }

    private static bool ContainsProjectAttestations(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratorAttestation is not null || ContainsProjectAttestations(node.ProjectReferences)) == true;

    private sealed class GeneratorAdmissionException(string message) : InvalidOperationException(message);

    private void VerifyGeneratorAttestations(CSharpHlsSnapshotV1 snapshot, string configuration,
        IReadOnlyDictionary<string, string> options, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> root)
    {
        if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options,
                out CSharpHlsGeneratorAttestationTrustV1? trust, out string? trustError, _token) || trust is null)
            throw new GeneratorAdmissionException(trustError ?? "Pinned generator attestation trust is invalid.");
        if (CSharpHlsGeneratorAttestationVerifierV1.HasUnconfirmedWithPinnedRequests(snapshot, trust,
                trust.PinnedSandboxRequests ?? root, configuration, _token))
            throw new GeneratorAdmissionException("CWHLS1017: generator signature, key pin, node inputs, receipt, output manifest or freshness check failed.");
    }

    /// <summary>Production entry shared with the CLI. The host supplies the same pinned
    /// request and option names, isolation, workspace and trust context as the process route.</summary>
    public static Task<CSharpHlsCompileResponse> CompileAsync(CSharpHlsCompileInput input, CancellationToken token = default) =>
        CompileCoreAsync(input, null, null, token);

    private static async Task<CSharpHlsCompileResponse> CompileCoreAsync(CSharpHlsCompileInput input,
        byte[]? reopenedBytes, HardwareBridgeStageRetention? borrowed, CancellationToken token,
        DualRootContinuation? consumeRoot = null)
    {
        if (token.IsCancellationRequested) return Cancelled();
        ArgumentNullException.ThrowIfNull(input);
        if (input.Options is null || reopenedBytes is null && string.IsNullOrWhiteSpace(input.RequestPath) ||
            string.IsNullOrWhiteSpace(input.Workspace) || !Digest(input.RequestSha256))
            return new(CompilerOutcome.Refused, "Expected the request, SHA-256 pin and workspace.", true);
        Dictionary<string, string> optional = new Dictionary<string, string>(input.Options, StringComparer.Ordinal);
        if (PreflightRunPolicyV2(input.RunPolicy, optional) is { } policyRefusal)
            return policyRefusal;
        if (optional.Values.Any(value => value is null))
            return new(CompilerOutcome.Refused, "Missing option value.", true);
        if (optional.Keys.Any(key => key is not ("--ram-circt-mlir-report" or "--ram-circt-mlir-report-sha256" or "--ram-pair-check-plan" or "--ram-pair-check-plan-sha256" or "--ram-pair-pins" or "--ram-pair-pins-sha256" or "--ram-pair-vectors" or "--ram-pair-vectors-sha256" or "--ram-cooperative-stop-file" or "--ram-candidate-pin-format" or "--expected-manifest-sha256" or "--require-missing-manifest" or "--ram-prefix-budget-ms" or "--writeback-hwir-sha256" or "--studio-graph-format" or "--fixed-binding-format" or "--root-sandbox-request" or "--root-sandbox-request-sha256" or "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                    "--generator-attestation-key-id" or "--generator-request-pins" or "--generator-request-pins-sha256" or "--producer-image-sha256" or "--producer-source-snapshot-sha256" or "--writeback-memory-mapping-sha256" or
                    "--fixed-point-check-sv" or "--fixed-point-check-sv-sha256" or
                    "--capture-receipt" or "--capture-receipt-sha256" or "--packed-state" or "--packed-state-sha256" or "--packed-optimization" or "--register-lowering" or "--materialization" or "--schedule" or "--schedule-sha256" or "--clocked-rtl" or "--clocked-firtool" or "--expected-hwir-sha256" or "--expected-mlir-sha256" or "--prototype-rtl-profile" or "--prototype-rtl-profile-sha256" or "--prototype-rtl-run-id" or "--memory-bir-format" or "--writeback-certificate-sha256" or
                    "--bridge-workspace" or "--bridge-key-file" or "--bridge-retention-manifest" or "--bridge-retention-sha256" or "--bridge-collect" or "--stage-store" or "--resume-stage" or "--schedule-store" or "--resume-schedule" or "--compare-forwarding" or "--snapshot-input" or "--stop-after" or "--result-format" or "--source-display-root" or "--schedule-circt" or "--validation-mode" or "--run-policy-session" or "--run-policy-result" or "--run-policy-session-sha256" or "--temporal-unit" or "--architecture" or "--architecture-unit" or "--ram-operator-budget" or "--ram-max-edges" or "--ram-max-ii" or "--ram-priorities" or "--temporal-max-edges" or "--ranked-report" or "--ranked-report-sha256" or "--resume-compatible" or "--run-policy-format" or "--elastic-stages" or "--elastic-module" or "--resume-elastic" or "--elastic-core-compact-plan" or "--elastic-core-pair-plan" or "--elastic-core-pair-plan-sha256" or "--elastic-core-pair-host" or "--elastic-core-pair-host-sha256" or "--elastic-core-native-capture" or "--elastic-core-native-capture-sha256" or "--elastic-core-circt-capture" or "--elastic-core-circt-capture-sha256" or "--elastic-core-pair-expectations" or "--elastic-core-pair-expectations-sha256" or "--elastic-core-prepare-pair" or "--elastic-core-check-sv" or "--elastic-core-check-sv-sha256" or "--elastic-core-check-report" or "--elastic-core-check-report-sha256" or "--elastic-trace" or "--elastic-trace-sha256" or "--dual-elastic-require-coverage" or "--dual-elastic-lineage" or "--dual-elastic-check-lineage" or "--dual-elastic-check-lineage-sha256" or "--dual-elastic-export" or "--dual-elastic-export-sha256" or "--dual-elastic-expectations" or "--dual-elastic-expectations-sha256" or "--dual-elastic-trace" or "--dual-elastic-trace-sha256" or "--dual-elastic-vectors" or "--dual-elastic-vectors-sha256" or "--dual-elastic-host" or "--dual-elastic-host-sha256" or "--dual-elastic-capture" or "--dual-elastic-capture-sha256" or "--fixed-point-profile" or "--fixed-point-fraction" or "--fixed-point-vectors" or "--fixed-point-vectors-sha256" or "--bridge-ledger-sha256")))
            return new(CompilerOutcome.Refused, null, true);
        try
        {
            CSharpHlsCompileResponse response = await new CSharpHlsCompileService(token, input.AuthorizePublicationClaim, input.UseStreamReceipt).ExecuteAsync(input, optional, reopenedBytes, borrowed, consumeRoot).ConfigureAwait(false);
            if (response.Outcome == CompilerOutcome.CandidateOnly &&
                response.Publication != (optional.ContainsKey("--stop-after") ? PublicationOutcome.NotRun : PublicationOutcome.Committed))
                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                {
                    status = "Refused", code = "CWHLS2003", publication = response.Publication.ToString(),
                    message = "The requested execution scope and publication outcome disagree."
                }), true, response.Publication);
            return response;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Cancelled();
        }

        static CSharpHlsCompileResponse Cancelled() => new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
            { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
    }

    internal const string ScalarStageSchema = "circuitweave.compiler-stage-result/v2";

    private static CSharpHlsCompileResponse ScalarStageResponse(CompilerStageResult result, HardwareSemanticGraph graph,
        string scheduleInputSha256, string producerImageSha256, string producerSourceSnapshotSha256,
        string? mappingFormat = null)
    {
        JsonSerializerOptions wire = new JsonSerializerOptions(JsonSerializerOptions.Web);
        wire.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        HwDiagnostic[] diagnostics = result.Diagnostics.Take(32).Select(d => d with
        {
            Message = d.Message.Length > 1024 ? d.Message[..1024] : d.Message,
            SourcePath = d.SourcePath is { Length: > 512 } ? null : d.SourcePath
        }).ToArray();
        byte[]? bindings = mappingFormat is not null && result.PhysicalBindings is { } physical
            ? mappingFormat == "scalar-mapping-v4"
                ? physical.EncodeCompositionV4(result.RequestSha256, result.SnapshotSha256, graph.BirId)
                : physical.EncodeCompositionV3(result.RequestSha256, result.SnapshotSha256, graph.BirId)
            : result.PhysicalBindings?.Encode();
        if (mappingFormat is not null && result.Outcome == CompilerOutcome.CandidateOnly && bindings is not { Length: > 0 and <= 96 * 1024 })
            throw new InvalidDataException("A scalar mapping stage requires the complete bounded mapping.");
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            status = result.Outcome.ToString(), stage = result.RequestedStage.ToString(), result.Invocation,
            bindingsSha256 = bindings is null ? null : Sha(bindings),
            bindingsBase64 = bindings is { Length: <= 96 * 1024 } ? bindings : null,
            bindingsBytes = bindings?.Length,
            result.RequestSha256, result.SnapshotSha256, graph.SemanticId, graph.BirId,
            scheduleInputSha256, producerImageSha256, producerSourceSnapshotSha256,
            stages = result.Graph, result.CheckpointSha256, result.HwirSha256, result.RtlSha256,
            result.PartialHwir, result.Artifacts, result.StageResults, diagnostics,
            omittedDiagnostics = result.Diagnostics.Length - diagnostics.Length,
            publication = "NotRun", verification = "NotRun", manifestSha256 = (string?)null
        }, wire);
        // Hash exactly the embedded UTF-8 object, without the enclosing envelope or newline.
        using MemoryStream buffer = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", ScalarStageSchema);
            writer.WriteString("resultSha256", Sha(body));
            writer.WritePropertyName("result");
            writer.WriteRawValue(body);
            writer.WriteEndObject();
        }
        if (buffer.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - 2)
            throw new InvalidDataException("Stage report exceeds the output budget.");
        return new(result.Outcome, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length)) { StageResult = result };
    }

    private static async Task<byte[]> ReadRequestAsync(string path, CancellationToken token, int maximum = CSharpHlsRequestReaderV2.MaxRequestBytes)
    {
        token.ThrowIfCancellationRequested();
        using FileStream input = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long length = input.Length;
        if (length < 1 || length > maximum)
            throw new InvalidDataException("Request exceeds its wire budget.");
        byte[] bytes = new byte[(int)length];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (await input.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0)
            throw new InvalidDataException("Request grew during read.");
        return bytes;
    }

    private sealed record SnapshotEnvelope(string Schema, string RequestSha256, string GraphSha256,
        int GraphBytes, byte[] Prefix, byte[] Suffix);

    private static async Task<(CSharpHlsRequestResultV2 Parsed, byte[] Graph)> ReadSnapshotAsync(string path, string graphPath, string expected,
        CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(graphPath) || !Digest(expected))
            throw new InvalidDataException("Expected a host-selected graph path and independent request pin.");
        byte[] wire = await ReadRequestAsync(path, token, 5 * 1024 * 1024).ConfigureAwait(false);
        SnapshotEnvelope? envelope = JsonSerializer.Deserialize<SnapshotEnvelope>(wire, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 3, AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        });
        if (envelope is not { Schema: "circuitweave.snapshot-addressed-request/v1", GraphBytes: > 0,
                Prefix.Length: > 0, Suffix.Length: > 0 } || !Digest(envelope.GraphSha256) ||
            !StringComparer.OrdinalIgnoreCase.Equals(envelope.RequestSha256, expected) ||
            envelope.Prefix.Length + envelope.Suffix.Length > 3 * 1024 * 1024 ||
            envelope.GraphBytes > CSharpHlsRequestReaderV2.MaxRequestBytes - envelope.Prefix.Length - envelope.Suffix.Length)
            throw new InvalidDataException("Snapshot envelope identity or budget mismatch.");
        byte[] owned = new byte[envelope.GraphBytes];
        Memory<byte> graph = owned.AsMemory();
        using FileStream stream = new FileStream(graphPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length != graph.Length) throw new InvalidDataException("Snapshot graph length mismatch.");
        await stream.ReadExactlyAsync(graph, token).ConfigureAwait(false);
        if (await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0 ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(graph.Span), Convert.FromHexString(envelope.GraphSha256)))
            throw new InvalidDataException("Snapshot graph pin mismatch.");
        return (CSharpHlsRequestReaderV2.ReadSnapshot(envelope.Prefix, owned, envelope.Suffix, expected, token), owned);
    }

    private async Task<CSharpHlsCompileResponse> ExecuteAsync(CSharpHlsCompileInput inputSpec, Dictionary<string, string> optional,
        byte[]? reopenedBytes, HardwareBridgeStageRetention? borrowed, DualRootContinuation? consumeRoot)
    {
        string[] imageNames = ["--producer-image-sha256", "--producer-source-snapshot-sha256"];
        bool hasAnyImageIdentity = imageNames.Any(optional.ContainsKey);
        bool hasAllImageIdentity = imageNames.All(optional.ContainsKey);
        string[] policyOptions = ["--validation-mode", "--run-policy-session", "--run-policy-result"];
        string? policyPin = optional.GetValueOrDefault("--run-policy-session-sha256");
        bool policyFormat = optional.TryGetValue("--run-policy-format", out string? runPolicyFormat);
        bool hasAnyPolicyOption = policyFormat || policyOptions.Any(optional.ContainsKey) || optional.ContainsKey("--run-policy-session-sha256");
        if (hasAnyPolicyOption && (policyFormat &&
            (runPolicyFormat is not ("refusal-v3" or CSharpHlsAppliedRunV1.Format) || policyPin is null) ||
            !policyOptions.All(name => !string.IsNullOrWhiteSpace(optional.GetValueOrDefault(name))) ||
            optional.GetValueOrDefault("--validation-mode") is not ("Prototype" or "Engineering" or "Qualification") ||
            !hasAllImageIdentity || imageNames.Any(name => !Digest(optional[name])) ||
            optional.ContainsKey("--run-policy-session-sha256") && !Digest(policyPin)))
        {
            // An explicit mode cannot enter the legacy publisher. This is a
            // preflight refusal, never a fabricated session/result or check receipt.
            string? requested = optional.GetValueOrDefault("--validation-mode");
            if (requested == "Prototype" && policyOptions.All(optional.ContainsKey) && !hasAllImageIdentity)
                return PolicyRefusal(requested, "ExecutionIsolationReceiptUnavailable",
                    "Prototype requires producer pins and a verifiable isolation receipt bound to this producer execution.");
            return PolicyRefusal(requested, "InvalidPolicyRequest",
                "Expected a supported mode, session, result path and producer identity pins.");
        }
        string? format = optional.GetValueOrDefault("--result-format");
        _ramCandidatePin = optional.ContainsKey("--ram-candidate-pin-format");
        if (_ramCandidatePin && (optional["--ram-candidate-pin-format"] != RamCandidatePinFormat || format != "ram-compilation-v2"))
            return new(CompilerOutcome.Refused, "RAM candidate pin requires an unranked final ram-compilation-v2 publication.", true);
        bool persistentElastic = format == "elastic-v2";
        bool dualElastic = format == "elastic-dual-v1";
        bool elasticCirctCore = format == "elastic-core-circt-mlir-v1";
        bool checkElasticCore = optional.ContainsKey("--elastic-core-check-report");
        if (checkElasticCore != optional.ContainsKey("--elastic-core-check-report-sha256") ||
            checkElasticCore && (!elasticCirctCore ||
                !Path.IsPathFullyQualified(optional["--elastic-core-check-report"]) ||
                !Digest(optional["--elastic-core-check-report-sha256"])))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Expected a pinned core MLIR report.", true);
        bool elastic = dualElastic || persistentElastic || elasticCirctCore || format == "elastic-v1";
        bool fixedPointPair = format == "fixed-point-circt-pair-v1";
        bool fixedPointSv = fixedPointPair || format == "fixed-point-circt-sv-v1";
        bool fixedPointMlir = fixedPointSv || format == "fixed-point-circt-mlir-v1";
        bool fixedPointMul = fixedPointMlir || format == "fixed-point-mul-v1";
        int fixedFraction = 0;
        string? fixedProfile = optional.GetValueOrDefault("--fixed-point-profile");
        string? fractionText = optional.GetValueOrDefault("--fixed-point-fraction");
        bool numericVectors = optional.ContainsKey("--fixed-point-vectors") ||
            optional.ContainsKey("--fixed-point-vectors-sha256");
        bool checkFixedPointSv = optional.TryGetValue("--fixed-point-check-sv", out string? fixedSvPath);
        if (fixedPointPair && !checkFixedPointSv ||
            checkFixedPointSv != optional.ContainsKey("--fixed-point-check-sv-sha256") ||
            checkFixedPointSv && (!fixedPointSv || !Path.IsPathFullyQualified(fixedSvPath!) ||
                !Digest(optional.GetValueOrDefault("--fixed-point-check-sv-sha256"))) ||
            fixedPointSv && ((!checkFixedPointSv && !OperatingSystem.IsLinux()) ||
                !ClockedParityObservation.CanonicalLinuxPath(optional.GetValueOrDefault("--clocked-firtool") ?? "") ||
                optional["--clocked-firtool"] == "/" ||
                !Digest(optional.GetValueOrDefault("--expected-hwir-sha256")) ||
                !Digest(optional.GetValueOrDefault("--expected-mlir-sha256"))))
            return new(CompilerOutcome.Refused, "FG10-FIXED-CIRCT: Expected pinned HWIR, MLIR and firtool, with Linux export or a pinned SV receipt.", true);
        if (fixedPointMlir && !numericVectors ||
            numericVectors && (!fixedPointMul || !optional.ContainsKey("--fixed-point-vectors") ||
                !Digest(optional.GetValueOrDefault("--fixed-point-vectors-sha256"))))
            return new(CompilerOutcome.Refused, "FG10-FIXED-POINT: Independent vectors require the numeric profile and a raw SHA pin.", true);
        if (fixedPointMul != optional.ContainsKey("--fixed-point-profile") ||
            fixedPointMul != optional.ContainsKey("--fixed-point-fraction") ||
            fixedPointMul && (!int.TryParse(fractionText, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out fixedFraction) ||
                fractionText != fixedFraction.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                !FixedPointMultiplyProfiles.IsSupported(fixedProfile, fixedFraction) ||
                optional.GetValueOrDefault("--architecture") != "fixed" ||
                optional.GetValueOrDefault("--stop-after") != "rtl" ||
                optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" ||
                !optional.ContainsKey("--schedule") || !optional.ContainsKey("--schedule-sha256") ||
                optional.Keys.Any(k => !(fixedPointSv && k is ("--clocked-firtool" or "--expected-hwir-sha256" or
                    "--expected-mlir-sha256" or "--fixed-point-check-sv" or "--fixed-point-check-sv-sha256")) &&
                    k is not ("--result-format" or "--fixed-point-profile" or
                    "--fixed-point-fraction" or "--fixed-point-vectors" or "--fixed-point-vectors-sha256" or "--architecture" or "--stop-after" or "--clocked-rtl" or
                    "--schedule" or "--schedule-sha256" or "--producer-image-sha256" or
                    "--producer-source-snapshot-sha256" or "--snapshot-input" or "--source-display-root" or
                    "--capture-receipt" or "--capture-receipt-sha256"))))
            return new(CompilerOutcome.Refused, "FG10-FIXED-POINT: Expected a pinned fixed schedule and supported 16-bit fixed-point scale.", true);
        bool scalarMapping = format is "scalar-mapping-v3" or "scalar-mapping-v4";
        bool stageV2 = scalarMapping || format == "scalar-stage-v2";
        bool clockedAuditedExport = format == "clocked-circt-sv-v2";
        bool clockedExport = clockedAuditedExport || format == "clocked-circt-sv-v1";
        bool guardedRamCirctSv = format == "ram-guarded-pair-circt-sv-v1";
        if (guardedRamCirctSv
            ? !OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(optional.GetValueOrDefault("--clocked-firtool") ?? "") ||
              !Path.IsPathFullyQualified(optional.GetValueOrDefault("--ram-circt-mlir-report") ?? "") ||
              optional.GetValueOrDefault("--ram-circt-mlir-report-sha256") is not { Length: 64 } reportPin ||
              !reportPin.All(char.IsAsciiHexDigitLower)
            : optional.ContainsKey("--ram-circt-mlir-report") || optional.ContainsKey("--ram-circt-mlir-report-sha256"))
            return new(CompilerOutcome.Refused, "Guarded RAM CIRCT SV requires Linux, an absolute firtool and a pinned absolute MLIR report.", true);
        bool clockedMlir = format == "clocked-mlir-v1" || clockedExport;
        string[] exportKeys = ["--clocked-firtool", "--expected-hwir-sha256", "--expected-mlir-sha256"];
        bool elasticCoreSv = elasticCirctCore && exportKeys.Any(optional.ContainsKey);
        bool checkElasticSv = optional.ContainsKey("--elastic-core-check-sv");
        if (optional.TryGetValue("--elastic-core-prepare-pair", out string? prepareElasticPair) &&
            (prepareElasticPair != "true" || !elasticCoreSv || !checkElasticSv))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Wrapper pair requires a pinned core SV receipt.", true);
        bool elasticPairExpectations = optional.ContainsKey("--elastic-core-pair-expectations");
        if (elasticPairExpectations != optional.ContainsKey("--elastic-core-pair-expectations-sha256") ||
            elasticPairExpectations && (prepareElasticPair != "true" || !elasticCoreSv || !checkElasticSv ||
                !Path.IsPathFullyQualified(optional["--elastic-core-pair-expectations"]) ||
                !Digest(optional["--elastic-core-pair-expectations-sha256"])))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Expected independently pinned wrapper pair expectations.", true);
        if (optional.TryGetValue("--elastic-core-compact-plan", out string? compactElasticPlan) &&
            (compactElasticPlan != "true" || !elasticPairExpectations))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Compact plan requires independent pair expectations.", true);
        string[] pairCaptureKeys = ["--elastic-core-pair-plan", "--elastic-core-pair-host",
            "--elastic-core-native-capture", "--elastic-core-circt-capture"];
        bool inspectElasticPair = pairCaptureKeys.Any(key => optional.ContainsKey(key) || optional.ContainsKey(key + "-sha256"));
        if (inspectElasticPair && (!elasticPairExpectations || pairCaptureKeys.Any(key =>
            !Path.IsPathFullyQualified(optional.GetValueOrDefault(key) ?? "") ||
            !Digest(optional.GetValueOrDefault(key + "-sha256")))))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Expected the pinned paired plan, host and both captures.", true);
        if (checkElasticSv != optional.ContainsKey("--elastic-core-check-sv-sha256") ||
            checkElasticSv && (!elasticCoreSv || !Path.IsPathFullyQualified(optional["--elastic-core-check-sv"]) ||
                !Digest(optional["--elastic-core-check-sv-sha256"])) ||
            elasticCoreSv && (!checkElasticCore || !exportKeys.All(optional.ContainsKey) ||
                !checkElasticSv && !OperatingSystem.IsLinux() ||
                !ClockedParityObservation.CanonicalLinuxPath(optional["--clocked-firtool"]) ||
                optional["--clocked-firtool"] == "/" ||
                !Digest(optional["--expected-hwir-sha256"]) || !Digest(optional["--expected-mlir-sha256"])))
            return new(CompilerOutcome.Refused, "FG14-ELASTIC-CIRCT: Expected a pinned core SV export or inspection scope.", true);
        if (clockedExport
            ? optional.GetValueOrDefault("--stop-after") != "rtl" ||
              !OperatingSystem.IsLinux() || !exportKeys.All(optional.ContainsKey) ||
              !Path.IsPathFullyQualified(optional["--clocked-firtool"]) ||
              !Digest(optional["--expected-hwir-sha256"]) || !Digest(optional["--expected-mlir-sha256"])
            : !elasticCoreSv && !fixedPointSv &&
                exportKeys.Any(key => optional.ContainsKey(key) && !(guardedRamCirctSv && key == "--clocked-firtool")))
            return new(CompilerOutcome.Refused, "Clocked SV export requires Linux, RTL stop, absolute firtool and both HWIR/MLIR pins.", true);
        bool transitionStage = format == "transition-stage-v1" || clockedMlir;
        bool foldedPublication = format == "ram-folded-publication-v1";
        bool birBoundWriteback = format == "ram-writeback-v2";
        bool sharedMappingWriteback = format == "ram-writeback-v9" ||
            foldedPublication && optional.GetValueOrDefault("--architecture") == "temporal";
        bool mappingWriteback = sharedMappingWriteback || format == "ram-writeback-v7" || foldedPublication;
        bool sharedHeaderFusionWriteback = sharedMappingWriteback || format == "ram-writeback-v8";
        bool headerFusionWriteback = sharedHeaderFusionWriteback || foldedPublication || format is "ram-writeback-v6" or "ram-writeback-v7";
        bool fullBirWriteback = headerFusionWriteback || format is "ram-writeback-v4" or "ram-writeback-v5";
        bool dedicatedFullBirWriteback = (foldedPublication && !sharedMappingWriteback) ||
            format is "ram-writeback-v5" or "ram-writeback-v6" or "ram-writeback-v7";
        bool sharedWriteback = sharedHeaderFusionWriteback || format is "ram-writeback-v3" or "ram-writeback-v4";
        bool writeback = sharedWriteback || dedicatedFullBirWriteback || birBoundWriteback || format == "ram-writeback-v1";
        string? writebackPin = optional.GetValueOrDefault("--writeback-certificate-sha256");
        string? writebackHwirPin = optional.GetValueOrDefault("--writeback-hwir-sha256");
        string? writebackMappingPin = optional.GetValueOrDefault("--writeback-memory-mapping-sha256");
        if (headerFusionWriteback &&
            (writebackPin is null && (writebackHwirPin is not null || optional.GetValueOrDefault("--stop-after") != "hwir") ||
             writebackPin is not null &&
                (!CanonicalWritebackPin(writebackPin) || !CanonicalWritebackPin(writebackHwirPin))))
            return new(CompilerOutcome.Refused,
                $"{format} supports initial discovery at HWIR and requires both lowercase SHA-256 pins for replay.", true);
        static bool CanonicalWritebackPin(string? pin) => pin is { Length: 64 } && pin.All(char.IsAsciiHexDigitLower);
        if (writebackMappingPin is not null &&
            (!mappingWriteback || writebackPin is null || writebackHwirPin is null ||
             !CanonicalWritebackPin(writebackMappingPin)))
            return new(CompilerOutcome.Refused,
                "The memory mapping pin requires a mapped folded replay with certificate and lowered HWIR pins.", true);
        if (foldedPublication && (writebackMappingPin is null || optional.ContainsKey("--stop-after") ||
            !CanonicalWritebackPin(optional.GetValueOrDefault("--resume-stage")) ||
            optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" || borrowed is not null || reopenedBytes is not null))
            return new(CompilerOutcome.Refused,
                "Folded publication requires a separate CandidateOnly RTL invocation with exact certificate, HWIR and mapping pins.", true);
        if (writebackHwirPin is not null &&
            (!(sharedWriteback || dedicatedFullBirWriteback) || !Digest(writebackPin) || !Digest(writebackHwirPin)))
            return new(CompilerOutcome.Refused, "A lowered HWIR pin requires writeback v3 or later and a certificate replay pin.", true);
        if (writebackPin is not null && (!writeback || !Digest(writebackPin)) ||
            writeback && (hasAnyPolicyOption ||
                !foldedPublication && (optional.GetValueOrDefault("--stop-after") is not ("hwir" or "rtl") ||
                    optional.ContainsKey("--clocked-rtl") != (optional["--stop-after"] == "rtl")) ||
                !optional.ContainsKey("--stage-store") || !optional.ContainsKey("--resume-stage") ||
                (sharedWriteback
                    ? optional.GetValueOrDefault("--architecture") != "temporal" ||
                        !HardwareCompiler.IsSharedWritebackSelection(optional.GetValueOrDefault("--architecture-unit"))
                    : optional.ContainsKey("--architecture") || optional.ContainsKey("--architecture-unit")) ||
                optional.Keys.Any(k => k is "--schedule" or
                    "--schedule-sha256" or "--schedule-store" or "--resume-schedule" or "--compare-forwarding" or
                    "--schedule-circt" or "--resume-compatible")))
            return new(CompilerOutcome.Refused, "Certified RAM writeback requires one exact HWIR checkpoint and a standalone HWIR or CandidateOnly RTL stop.", true);
        if (transitionStage && (optional.GetValueOrDefault("--stop-after") is not ("hwir" or "rtl") ||
            optional.ContainsKey("--clocked-rtl") != (optional["--stop-after"] == "rtl") ||
            optional.Keys.Any(k => !exportKeys.Contains(k) && k is not ("--result-format" or "--stop-after" or "--clocked-rtl" or
                "--producer-image-sha256" or "--producer-source-snapshot-sha256" or "--source-display-root" or
                "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                "--generator-attestation-key-id" or "--generator-request-pins" or "--generator-request-pins-sha256" or "--root-sandbox-request" or "--root-sandbox-request-sha256"))))
            return new(CompilerOutcome.Refused, "Transition stage requires a standalone HWIR or CandidateOnly RTL stop.", true);
        bool rankedPublication = format == "ram-ranked-publication-v1";
        string? expectedManifest = optional.GetValueOrDefault("--expected-manifest-sha256");
        string? missingManifest = optional.GetValueOrDefault("--require-missing-manifest");
        if ((expectedManifest is not null || missingManifest is not null) &&
            (!rankedPublication && !foldedPublication || expectedManifest is not null &&
                (!Digest(expectedManifest) || !expectedManifest.All(char.IsAsciiHexDigitLower) || missingManifest is not null) ||
             missingManifest is not null and not "true"))
            return new(CompilerOutcome.Refused, "RAM publication requires one canonical pointer precondition.", true);
        if (foldedPublication && expectedManifest is null && missingManifest is null)
            return new(CompilerOutcome.Refused, "Folded publication requires an expected manifest or an approved missing pointer.", true);
        if (rankedPublication != optional.ContainsKey("--ranked-report") ||
            rankedPublication != optional.ContainsKey("--ranked-report-sha256") ||
            rankedPublication && !Digest(optional["--ranked-report-sha256"]))
            return new(CompilerOutcome.Refused, "Expected independently approved ranked stdout and SHA-256.", true);
        bool ranked = format == "ram-ranked-v1";
        bool temporalSearch = format == "temporal-structural-v1";
        if (optional.TryGetValue("--ram-cooperative-stop-file", out string? stopFile))
        {
            string? parent = Path.GetDirectoryName(Path.GetFullPath(inputSpec.Workspace));
            if (format != "ram-folded-search-v2" || parent is null || !Path.IsPathFullyQualified(stopFile) ||
                !string.Equals(stopFile, Path.Combine(parent, "ram-stop-request"), StringComparison.Ordinal))
                return new(CompilerOutcome.Refused, "Invalid cooperative RAM stop file.", true);
        }
        bool foldedPrefix = format == "ram-folded-search-v2";
        bool foldedSearch = format == "ram-folded-search-v1" || foldedPrefix;
        bool includeComparison = format == "ram-structural-v5" || foldedSearch;
        bool includePortLineage = format == "ram-structural-v4" || includeComparison;
        bool extendedSearch = ranked || format == "ram-structural-v3" || includePortLineage;
        int? prefixBudget = Bound(optional.GetValueOrDefault("--ram-prefix-budget-ms"));
        if (prefixBudget.HasValue && (prefixBudget is < 1 or > RamArchitectureIntent.MaximumSeconds * 1000 ||
            format is not ("ram-structural-v3" or "ram-structural-v4" or "ram-structural-v5" or "ram-folded-search-v2") ||
            !Digest(optional.GetValueOrDefault("--resume-stage")) || !optional.ContainsKey("--stage-store")))
            return new(CompilerOutcome.Refused, "Interrupted search reporting requires a pinned v3/v4 RAM search and a supported millisecond budget.", true);
        bool compatible = optional.TryGetValue("--resume-compatible", out string? prefix);
        if (hasAnyPolicyOption && (stageV2 || elastic || optional.ContainsKey("--elastic-stages") || optional.ContainsKey("--elastic-module") || compatible || rankedPublication || extendedSearch || temporalSearch ||
            optional.GetValueOrDefault("--architecture") == "ram-variants" || optional.ContainsKey("--temporal-unit") ||
            optional.ContainsKey("--ram-priorities") || optional.ContainsKey("--temporal-max-edges")))
            return PolicyRefusal(optional.GetValueOrDefault("--validation-mode"), "InvalidPolicyRequest",
                "The policy session does not cover compatible resume, temporal-unit overrides, architecture search or ranking.");
        int outputStages = 0;
        if (optional.TryGetValue("--resume-elastic", out string? elasticPin) &&
            (!persistentElastic || !Digest(elasticPin) || optional.ContainsKey("--resume-stage") ||
             optional.ContainsKey("--resume-schedule") || compatible) ||
            persistentElastic && !optional.ContainsKey("--stage-store"))
            return new(CompilerOutcome.Refused, "Elastic v2 requires a stage store and at most one explicit replay pin.", true);
        string[] dualInputs = ["--dual-elastic-export", "--dual-elastic-expectations", "--dual-elastic-trace"];
        bool dualLineage = optional.TryGetValue("--dual-elastic-lineage", out string? lineageOption);
        bool checkDualLineage = optional.ContainsKey("--dual-elastic-check-lineage");
        if (checkDualLineage != optional.ContainsKey("--dual-elastic-check-lineage-sha256") ||
            dualLineage && (lineageOption != "true" || !dualElastic || checkDualLineage ||
                !Path.IsPathFullyQualified(optional.GetValueOrDefault("--dual-elastic-export") ?? "") ||
                !Digest(optional.GetValueOrDefault("--dual-elastic-export-sha256")) ||
                dualInputs.Skip(1).Any(key => optional.ContainsKey(key) || optional.ContainsKey(key + "-sha256"))) ||
            checkDualLineage && (!dualElastic || !Path.IsPathFullyQualified(optional["--dual-elastic-check-lineage"]) ||
                !Digest(optional["--dual-elastic-check-lineage-sha256"])))
            return new(CompilerOutcome.Refused, "FG08-DUAL-LINEAGE: Expected a pinned export or lineage inspection.", true);
        bool inspectDual = !dualLineage && dualInputs.Any(key => optional.ContainsKey(key) || optional.ContainsKey(key + "-sha256"));
        if (optional.TryGetValue("--dual-elastic-require-coverage", out var coverage) &&
            (!IsDualCoverageMode(coverage) || !inspectDual || !dualElastic))
            return new(CompilerOutcome.Refused, $"FG-08/09-COVERAGE: Expected {DualCoverageModes} with dual elastic inspection.", true);
        if (checkDualLineage && !inspectDual || inspectDual && (!dualElastic || dualInputs.Any(key =>
            !optional.ContainsKey(key) || !Digest(optional.GetValueOrDefault(key + "-sha256")))))
            return new(CompilerOutcome.Refused, "Dual elastic inspection requires all three independently pinned artifacts.", true);
        bool dualVectors = optional.ContainsKey("--dual-elastic-vectors") || optional.ContainsKey("--dual-elastic-vectors-sha256");
        string[] dualCaptureInputs = ["--dual-elastic-host", "--dual-elastic-capture"];
        bool dualCapture = dualCaptureInputs.Any(key => optional.ContainsKey(key) || optional.ContainsKey(key + "-sha256"));
        if (dualVectors && (!inspectDual || !optional.ContainsKey("--dual-elastic-vectors") ||
                !Digest(optional.GetValueOrDefault("--dual-elastic-vectors-sha256"))) ||
            dualCapture && (!dualVectors || dualCaptureInputs.Any(key =>
                !optional.ContainsKey(key) || !Digest(optional.GetValueOrDefault(key + "-sha256")))))
            return new(CompilerOutcome.Refused, "Dual elastic EXT03 requires pinned vectors and both host/capture inputs for import.", true);
        bool hasElasticTrace = optional.TryGetValue("--elastic-trace", out string? elasticTracePath);
        bool hasElasticTracePin = optional.TryGetValue("--elastic-trace-sha256", out string? elasticTraceSha256);
        if (hasElasticTrace != hasElasticTracePin ||
            hasElasticTrace && (!persistentElastic || elasticPin is null || !Digest(elasticTraceSha256)))
            return new(CompilerOutcome.Refused, "Elastic trace inspection requires a pinned trace and --resume-elastic.", true);
        if (elastic != optional.ContainsKey("--elastic-stages") || elastic != optional.ContainsKey("--elastic-module") ||
            elastic && (!ValidElasticOptions(optional, inputSpec.OwnedSchedule is not null, out outputStages) || compatible) ||
            dualElastic && (optional.ContainsKey("--stage-store") || optional.ContainsKey("--resume-stage") ||
                optional["--elastic-module"].Length > 110))
            return new(CompilerOutcome.Refused, "Expected one fixed CandidateOnly RTL stop with a pinned schedule, wrapper module and 0..16 output stages.", true);
        int? temporalEdges = Bound(optional.GetValueOrDefault("--temporal-max-edges"));
        if (ranked != optional.ContainsKey("--ram-priorities") ||
            ranked && (optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" ||
                !optional.ContainsKey("--resume-stage") || optional["--ram-priorities"] is not { Length: > 0 and <= 512 }) ||
            temporalSearch != temporalEdges.HasValue || temporalSearch &&
            (temporalEdges is not (>= 4 and <= 18) || optional.GetValueOrDefault("--architecture") != "temporal" ||
             optional.GetValueOrDefault("--stop-after") != "hwir" || optional.ContainsKey("--architecture-unit")))
            return new(CompilerOutcome.Refused, "Invalid architecture search scope, priorities or bounds.", true);
        bool guardedRamIntentProbe = format == "ram-guarded-pair-write-probe-plan-v3";
        bool guardedRamStateProbe = guardedRamIntentProbe || format == "ram-guarded-pair-write-probe-plan-v2";
        bool guardedRamWriteProbe = guardedRamStateProbe || format == "ram-guarded-pair-write-probe-plan-v1";
        bool checkGuardedPlan = optional.ContainsKey("--ram-pair-check-plan");
        if (checkGuardedPlan != optional.ContainsKey("--ram-pair-check-plan-sha256") ||
            checkGuardedPlan && (!guardedRamWriteProbe ||
                !Path.IsPathFullyQualified(optional["--ram-pair-check-plan"]) ||
                !Digest(optional["--ram-pair-check-plan-sha256"])))
            return new(CompilerOutcome.Refused, "Guarded write-probe replay requires a pinned timing plan.", true);
        bool guardedRamCirctMlir = guardedRamCirctSv || format == "ram-guarded-pair-circt-mlir-v1";
        bool guardedRamRtlPlan = guardedRamWriteProbe || format == "ram-guarded-pair-rtl-plan-v1";
        bool guardedRamTrace = guardedRamRtlPlan || guardedRamCirctMlir || format == "ram-guarded-pair-trace-v1";
        bool guardedRamReplay = guardedRamTrace || format == "ram-guarded-pair-replay-v1";
        if (guardedRamTrace != optional.ContainsKey("--ram-pair-vectors") ||
            guardedRamTrace != optional.ContainsKey("--ram-pair-vectors-sha256") ||
            guardedRamTrace && (string.IsNullOrWhiteSpace(optional.GetValueOrDefault("--ram-pair-vectors")) ||
                optional.GetValueOrDefault("--ram-pair-vectors-sha256") is not { Length: 64 } vectorPin ||
                !vectorPin.All(char.IsAsciiHexDigitLower)))
            return new(CompilerOutcome.Refused, "Guarded RAM trace requires an exclusive vectors path and lowercase SHA-256 pin.", true);
        if (guardedRamReplay != optional.ContainsKey("--ram-pair-pins") ||
            guardedRamReplay != optional.ContainsKey("--ram-pair-pins-sha256") ||
            guardedRamReplay && (optional.GetValueOrDefault("--architecture") != "temporal" ||
                optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" ||
                optional.GetValueOrDefault("--stop-after") != "rtl" || !optional.ContainsKey("--stage-store") ||
                !Digest(optional.GetValueOrDefault("--ram-pair-pins-sha256")) ||
                optional.GetValueOrDefault("--memory-bir-format") is not
                    (CSharpHlsProduceCommand.SnapshotBoundMemoryBirFormat or CSharpHlsProduceCommand.FrontendPinnedMemoryBirFormat) ||
                optional.Keys.Any(k => k is not ("--result-format" or "--architecture" or "--clocked-rtl" or
                    "--stop-after" or "--stage-store" or "--memory-bir-format" or "--ram-pair-pins" or "--ram-pair-pins-sha256" or
                    "--ram-pair-vectors" or "--ram-pair-vectors-sha256" or
                    "--ram-pair-check-plan" or "--ram-pair-check-plan-sha256" or
                    "--ram-circt-mlir-report" or "--ram-circt-mlir-report-sha256" or "--clocked-firtool" or
                    "--producer-image-sha256" or "--producer-source-snapshot-sha256" or "--snapshot-input" or
                    "--capture-receipt" or "--capture-receipt-sha256"))))
            return new(CompilerOutcome.Refused, "Guarded RAM pair replay requires a pinned pair, snapshot-bound BIR store and CandidateOnly RTL stop.", true);
        bool exactPublication = rankedPublication || format == "ram-compilation-v2";
        bool unifiedResult = format == "compilation-v1" || exactPublication;
        if (exactPublication && (optional.GetValueOrDefault("--architecture") != "temporal" ||
            RamStagedPolicy.Parse(optional.GetValueOrDefault("--architecture-unit")) is null ||
            !optional.ContainsKey("--resume-stage") || !optional.ContainsKey("--stage-store") ||
            optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" || optional.ContainsKey("--stop-after")))
            return new(CompilerOutcome.Refused, "Expected an exact RAM architecture or HWIR and CandidateOnly RTL.", true);
        bool structuralReport = extendedSearch || format is "ram-structural-v1" or "ram-structural-v2";
        if (foldedSearch && (!Digest(optional.GetValueOrDefault("--resume-stage")) || !optional.ContainsKey("--stage-store")))
            return new(CompilerOutcome.Refused, "Folded RAM search requires a pinned BIR checkpoint and stage store.", true);
        if (structuralReport ? optional.GetValueOrDefault("--architecture") != "ram-variants" ||
            optional.GetValueOrDefault("--stop-after") != (ranked ? "rtl" : "hwir") : format is not null && !unifiedResult && !temporalSearch && !elastic && !fixedPointMul && !stageV2 && !transitionStage && !writeback && !guardedRamReplay)
        {
            return new(CompilerOutcome.Refused, null, true);
        }
        if (optional.ContainsKey("--temporal-unit") && optional.ContainsKey("--architecture-unit"))
            return new(CompilerOutcome.Refused, null, true);
        if (optional.TryGetValue("--temporal-unit", out string? temporalUnit))
        {
            if (!unifiedResult || temporalUnit is not ("add" or "sub" or "mul" or "and" or "or" or "xor") ||
                new[] { "--schedule", "--schedule-sha256", "--schedule-circt", "--schedule-store", "--resume-schedule",
                    "--stage-store", "--resume-stage", "--stop-after", "--compare-forwarding",
                    "--prototype-rtl-profile", "--prototype-rtl-profile-sha256", "--prototype-rtl-run-id" }.Any(optional.ContainsKey))
                return new(CompilerOutcome.Refused, null, true);
            _temporalUnit = temporalUnit;
        }
        string architecture = optional.GetValueOrDefault("--architecture", "fixed");
        string? architectureUnit = optional.GetValueOrDefault("--architecture-unit");
        if (extendedSearch && architectureUnit is { Length: > 8192 })
            return new(CompilerOutcome.Refused, "RAM policy list exceeds the bounded search envelope.", true);
        RamCapacitySearch? capacitySearch = architecture == "ram-variants" ? RamCapacitySearch.Parse(architectureUnit) : null;
        string[]? capacities = architecture == "ram-variants" && capacitySearch is null
            ? (architectureUnit ?? HardwareCompiler.DefaultRamVariantCapacity).Split('/')
            : null;
        RamPhysicalBudget? requestedBudget = RamPhysicalBudget.Parse(optional.GetValueOrDefault("--ram-operator-budget"));
        if (optional.ContainsKey("--ram-operator-budget") && (requestedBudget is null || architecture != "ram-variants" ||
            optional.GetValueOrDefault("--stop-after") != (ranked ? "rtl" : "hwir")))
            return new(CompilerOutcome.Refused, "RAM operator budgets require an HWIR search or ranked RTL preview.", true);
        static int? Bound(string? text) => text is null ? null :
            int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out int value) && value > 0 && value.ToString(System.Globalization.CultureInfo.InvariantCulture) == text ? value : 0;
        int? edges = Bound(optional.GetValueOrDefault("--ram-max-edges"));
        int? interval = Bound(optional.GetValueOrDefault("--ram-max-ii"));
        if (edges == 0 || interval == 0 || !extendedSearch && (edges.HasValue || interval.HasValue))
            return new(CompilerOutcome.Refused, "Positive timing bounds require ram-structural-v3, ram-structural-v4, ram-structural-v5 or ram-ranked-v1.", true);
        RamArchitectureIntent? intentV3 = null;
        if (extendedSearch)
        {
            try
            {
                intentV3 = RamArchitectureIntent.Parse(capacities ?? throw new InvalidDataException(
                    "Use explicit policies for bounded architecture search."), requestedBudget) with
                    { MaximumEnabledEdges = edges, MaximumInitiationInterval = interval };
            }
            catch (InvalidDataException ex)
            {
                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                { status = "UnsupportedPolicy", reasonCode = "unsupportedPolicy", message = ex.Message }), true);
            }
        }
        bool ramStageOnly = optional.ContainsKey("--stop-after") && optional.ContainsKey("--stage-store");
        if (!sharedWriteback && architectureUnit?.StartsWith("v2-", StringComparison.Ordinal) == true ||
            architecture is not ("fixed" or "temporal" or "fsm" or "ram-variants") ||
            (architecture == "ram-variants"
                ? !extendedSearch && capacitySearch is null && !HardwareCompiler.ValidRamVariantCapacities(capacities!)
                : (architecture == "temporal" && !temporalSearch && !guardedRamReplay) != (architectureUnit is not null)) ||
            architecture != "ram-variants" && architectureUnit is not null && !sharedWriteback && !RamAllocationPlan.SupportsTemporalUnit(architectureUnit) ||
            architecture != "fixed" && (!unifiedResult && !ramStageOnly && !temporalSearch && !foldedPublication || optional.ContainsKey("--temporal-unit")))
            return new(CompilerOutcome.Refused, null, true);
        string[] attestationNames = ["--generator-attestation-public-key", "--generator-attestation-public-key-sha256", "--generator-attestation-key-id"];
        bool hasAnyAttestationOption = attestationNames.Any(optional.ContainsKey);
        string? sandboxPath = optional.GetValueOrDefault("--root-sandbox-request");
        string? sandboxPin = optional.GetValueOrDefault("--root-sandbox-request-sha256");
        if ((sandboxPath is not null || sandboxPin is not null) &&
            (string.IsNullOrWhiteSpace(sandboxPath) || !Digest(sandboxPin) || !attestationNames.All(optional.ContainsKey)))
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS1017", message = "Root sandbox comparison requires the frozen document, its independent SHA-256 and all signer pins." }), true);
        bool hasAllAttestationOptions = attestationNames.All(optional.ContainsKey);
        if (hasAnyAttestationOption != hasAllAttestationOptions || hasAnyImageIdentity != hasAllImageIdentity ||
            hasAllImageIdentity && imageNames.Any(name => !Digest(optional[name])))
        {
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS2003", message = "Producer image identity and generator attestation options must each be supplied as complete, valid groups." }), true);
        }
        string[] rtlOptions = ["--prototype-rtl-profile", "--prototype-rtl-profile-sha256", "--prototype-rtl-run-id"];
        bool isolatedRtl = rtlOptions.Any(optional.ContainsKey);
        if (isolatedRtl && (!rtlOptions.All(optional.ContainsKey) || !Digest(optional[rtlOptions[1]])))
        {
            return new(CompilerOutcome.Refused, null, true);
        }
        bool signedOptions = hasAllAttestationOptions;
        _sourceDisplayRoot = optional.TryGetValue("--source-display-root", out string? displayRoot) && IsPortableAbsoluteRoot(displayRoot)
            ? displayRoot : null;
        if (optional.ContainsKey("--source-display-root") && _sourceDisplayRoot is null)
        {
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS2003", message = "Source display root must be a bounded absolute Windows, UNC or POSIX path." }), true);
        }
        try
        {
            CSharpHlsTransitionV1? transition = null;
            CSharpHlsRequestResultV2 parsed;
            byte[] bytes;
            bool segmented = optional.TryGetValue("--snapshot-input", out string? graphPath);
            if (segmented)
                (parsed, bytes) = await ReadSnapshotAsync(inputSpec.RequestPath, graphPath!, inputSpec.RequestSha256, _token).ConfigureAwait(false);
            else
            {
                bytes = reopenedBytes ?? await ReadRequestAsync(inputSpec.RequestPath, _token).ConfigureAwait(false);
                parsed = CSharpHlsRequestReaderV2.ReadForProduction(bytes, inputSpec.RequestSha256, out transition, _token);
            }
            _token.ThrowIfCancellationRequested();
            if (parsed.Status != "Ready" || parsed.Inputs is null || parsed.Request is null)
            {
                return new(parsed.Status == "NeedsContract" ? CompilerOutcome.NeedsContract : CompilerOutcome.Refused, JsonSerializer.Serialize(new { status = parsed.Status, code = parsed.Code, message = parsed.Message }));
            }
            if (consumeRoot is not null && (transition is not null || parsed.RamTransition is not null ||
                parsed.PackedTransition is not null))
                return new(CompilerOutcome.Refused, "Dual root composition requires scalar C# requests.", true);
            if (_temporalUnit is not null && (parsed.RamTransition is not null ||
                    parsed.PackedTransition is null && transition is null))
                return new(CompilerOutcome.Refused, null, true);
            // Both transport readers have matched this pin to the exact owned request bytes.
            string requestSha256 = inputSpec.RequestSha256.ToLowerInvariant();
            if (!hasAllImageIdentity)
                throw new InvalidDataException("CWHLS2003: producer image and source snapshot SHA-256 pins are required for publication receipts.");
            string producerImageSha256 = optional["--producer-image-sha256"].ToLowerInvariant();
            string producerSourceSnapshotSha256 = optional["--producer-source-snapshot-sha256"].ToLowerInvariant();
            CSharpHlsRequestV2 request = parsed.Request;
            if (runPolicyFormat == CSharpHlsAppliedRunV1.Format)
                return PolicyRefusal(optional["--validation-mode"], "AppliedRunAuthorityUnavailable",
                    "Applied execution requires an approved isolation receipt and an authorized atomic publication route.");
            if (hasAnyPolicyOption)
                return await RefuseUnestablishedPolicyAsync(optional, requestSha256, parsed.SnapshotDigest!,
                    producerImageSha256, producerSourceSnapshotSha256, request.ProfileId).ConfigureAwait(false);
            (string Snapshot, string? Graph, string? Scalar)? bridgeIdentity = ReadBridgeIdentity(optional, bytes, request, transition is not null, segmented, borrowed is not null);
            if (borrowed is not null && (borrowed.ApprovedScalarRequestSha256 is not { } scalarPin ||
                request.Snapshot.TargetFramework != borrowed.ApprovedTargetFramework ||
                request.Configuration != borrowed.ApprovedConfiguration ||
                (transition is null ? requestSha256 : parsed.ScalarRequestSha256) != scalarPin))
                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.project-reuse-refusal/v1", status = "Refused", code = "CWHLS3001",
                    reasonCode = "Stale", hasFreshCscEvidence = false, publication = "NotRun", verification = "NotRun"
                }), true);
            StudioSupplementArtifact[] captureSupplements = ReadCaptureReceipt(optional, requestSha256, request, bridgeIdentity, _token);
            bool hasGeneratorAttestations = request.Snapshot.GeneratorAttestation is not null ||
                ContainsProjectAttestations(request.Snapshot.ProjectReferences);
            if (sandboxPath is not null && request.Snapshot.GeneratorAttestation is null)
                throw new GeneratorAdmissionException("The requested document has no signed root observation.");
            bool schemaSupportsGeneratorAttestations =
                CSharpHlsRequestReaderV2.SupportsGeneratorAttestations(request.SchemaVersion);
            if (hasGeneratorAttestations)
            {
                if (!signedOptions || !schemaSupportsGeneratorAttestations)
                    throw new GeneratorAdmissionException("CWHLS1017: request schema with generator attestations requires the externally pinned public key and key id.");
                Dictionary<string, ReadOnlyMemory<byte>> rootRequests = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase);
                if (sandboxPath is not null)
                {
                    try
                    {
                        byte[] document = await ReadRequestAsync(sandboxPath, _token,
                            CircuitWeave.RoslynSandbox.RoslynGeneratorSandboxRequestJsonV2.MaximumDocumentBytes).ConfigureAwait(false);
                        if (!CSharpHlsGeneratorAttestationVerifierV1.MatchesRootDocument(request.Snapshot,
                            document, sandboxPin!.ToLowerInvariant(), _token))
                            throw new GeneratorAdmissionException("Frozen sandbox document differs from the signed root request.");
                        rootRequests.Add(sandboxPin!, document);
                    }
                    catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                        or ArgumentException or JsonException or FormatException)
                    {
                        throw new GeneratorAdmissionException("Cannot authenticate the canonical root sandbox document.");
                    }
                }
                VerifyGeneratorAttestations(request.Snapshot, request.Configuration, optional, rootRequests);
            }
            else if (optional.ContainsKey("--generator-request-pins") || optional.ContainsKey("--generator-request-pins-sha256") ||
                     request.CaptureSha256 is not null && !CSharpHlsGeneratorAttestationVerifierV1.HasExactReceiptCoverage(request.Snapshot, _token))
                throw new GeneratorAdmissionException("CWHLS1017: signed node coverage differs from the generator request inventory.");
            else if (request.SchemaVersion == CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations)
                throw new GeneratorAdmissionException("CWHLS1017: request schema v9 has no signed generator observation.");
            _token.ThrowIfCancellationRequested();
            CSharpHlsIntentV1 intent = request.Intent;
            HwToolchainIdentity toolchain = new(request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
                request.ProfileId, request.Toolchain.BackendId, request.Toolchain.RoslynVersion);
            if (request.Toolchain.RoslynVersion != typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation)
                    .Assembly.GetName().Version?.ToString())
                throw new InvalidDataException("Pinned Roslyn version differs from the loaded compiler.");
            CompilerStep? stopAfter = optional.GetValueOrDefault("--stop-after") switch
            {
                null => null,
                "bir" => CompilerStep.Bir,
                "architecture" => CompilerStep.Architecture,
                "schedule" => CompilerStep.Schedule,
                "hwir" => CompilerStep.Hwir,
                "rtl" => CompilerStep.Rtl,
                _ => throw new InvalidDataException("Unknown scheduled stop stage.")
            };
            bool compare = optional.TryGetValue("--compare-forwarding", out string? compareMode);
            bool pinnedRam = parsed.RamTransition is not null;
            bool includeStudioGraph = optional.TryGetValue("--studio-graph-format", out string? graphFormat);
            bool includeFixedBindings = optional.TryGetValue("--fixed-binding-format", out string? fixedBindingFormat);
            bool hasSchedule = optional.ContainsKey("--schedule") || inputSpec.OwnedSchedule is not null;
            bool includeRamGraph = includeStudioGraph && pinnedRam && graphFormat == StudioVisualizationSchemas.GraphV2;
            if (includeRamGraph && (format is not ("compilation-v1" or "ram-compilation-v2") ||
                stopAfter is not null || compare || isolatedRtl || rankedPublication ||
                architecture is not ("temporal" or "fsm") ||
                format == "compilation-v1" && RamStagedPolicy.Parse(architectureUnit) is not null ||
                optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" || !optional.ContainsKey("--stage-store")))
                throw new InvalidDataException("RAM graph v2 requires an unranked final RAM compilation with CandidateOnly RTL and a stage store.");
            if (includeStudioGraph && !includeRamGraph && (graphFormat is not (StudioVisualizationSchemas.Graph or StudioVisualizationSchemas.GraphV2) || pinnedRam ||
                parsed.PackedTransition is not null || transition is not null || stopAfter is not null ||
                architecture != "fixed" || hasSchedule && (graphFormat != StudioVisualizationSchemas.GraphV2 || !includeFixedBindings)))
                throw new InvalidDataException("Structural graph export requires a final scalar publication. Scheduled publications require graph v2 and fixed bindings.");
            if (includeFixedBindings && (fixedBindingFormat != FixedBindingPublicationSchema || format != "compilation-v1" ||
                pinnedRam || parsed.PackedTransition is not null || transition is not null || stopAfter is not null ||
                architecture != "fixed" || compare || isolatedRtl ||
                (!optional.ContainsKey("--schedule") && inputSpec.OwnedSchedule is null)))
                throw new InvalidDataException("Fixed bindings export requires a final scheduled fixed compilation-v1 publication.");
            if (guardedRamReplay && (!pinnedRam || transition is not null || borrowed is not null))
                throw new InvalidDataException("Guarded RAM pair replay requires an ordinary pinned cyclic RAM request.");
            if (writeback && (!pinnedRam || transition is not null || isolatedRtl))
                throw new InvalidDataException("Certified writeback requires a pinned cyclic RAM request.");
            if (stageV2 && (pinnedRam || compare || architecture != "fixed" || stopAfter is null ||
                (!optional.ContainsKey("--schedule") && inputSpec.OwnedSchedule is null) || isolatedRtl))
                throw new InvalidDataException("Scalar stage v2 requires one fixed scheduled stage stop.");
            if (scalarMapping && stopAfter is not (CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl))
                throw new InvalidDataException("Scalar mapping requires a verified Schedule, HWIR or RTL stage.");
            if (temporalSearch && pinnedRam)
                throw new InvalidDataException("Temporal exploration requires a scalar root.");
            if (architectureUnit?.StartsWith("v1-", StringComparison.Ordinal) == true &&
                (!pinnedRam || !exactPublication && (unifiedResult || stopAfter is not (CompilerStep.Architecture or CompilerStep.Hwir))))
                throw new InvalidDataException("This allocation requires a pinned RAM Architecture or HWIR stage request.");
            if ((architectureUnit is "add,mul" or "mul3" || RamAllocationPlan.TryChannelCounts(architectureUnit, out _, out _)) && !pinnedRam)
                throw new InvalidDataException("This temporal allocation requires a cyclic RAM input.");
            if (compare && (compareMode != "both" || stopAfter is not (CompilerStep.Hwir or CompilerStep.Rtl) ||
                optional.ContainsKey("--schedule-circt")))
                throw new InvalidDataException("Forwarding comparison requires a retained schedule and an HWIR or RTL stop.");
            bool variantSet = architecture == "ram-variants";
            if (variantSet && (!pinnedRam || (stopAfter is null ? !unifiedResult : stopAfter != (ranked ? CompilerStep.Rtl : CompilerStep.Hwir) || unifiedResult) ||
                !optional.ContainsKey("--stage-store")))
                throw new InvalidDataException("RAM variants require a cyclic RAM request, a stage store and either an HWIR stage response or compilation-v1 publication.");
            bool alternateArchitecture = architecture != "fixed";
            CompilerStageKey? compatibleBir = null;
            if (compatible)
            {
                if (alternateArchitecture || pinnedRam || compare || isolatedRtl ||
                    stopAfter is not (CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl) ||
                    borrowed is null && !optional.ContainsKey("--bridge-workspace") || !optional.ContainsKey("--stage-store") ||
                    (!optional.ContainsKey("--schedule") && inputSpec.OwnedSchedule is null) ||
                    new[] { "--resume-stage", "--schedule-store", "--resume-schedule", "--schedule-circt" }.Any(optional.ContainsKey))
                    throw new InvalidDataException("Compatible resume requires exact semantic,BIR stage keys, fixed constraints, HB retention and a schedule, hwir or rtl stop.");
                compatibleBir = ScalarResumePrefix.Parse(prefix).Bir;
            }
            RetainedSchedule? schedule = ReadSchedule(optional, requestSha256, out StudioSupplementArtifact? scheduleArtifact,
                clockedInterfaceOnly: alternateArchitecture, ownedSchedule: inputSpec.OwnedSchedule);
            if (!alternateArchitecture && optional.ContainsKey("--architecture") && schedule is null)
                throw new InvalidDataException("Explicit fixed-pipeline selection requires a pinned schedule.");
            if (alternateArchitecture && (pinnedRam
                ? schedule is not null || new[] { "--schedule-circt", "--schedule-store", "--resume-schedule",
                    "--compare-forwarding" }.Any(optional.ContainsKey)
                : schedule is null || new[] { "--schedule-circt", "--schedule-store", "--resume-schedule",
                    "--stage-store", "--resume-stage", "--compare-forwarding" }.Any(optional.ContainsKey) ||
                    !temporalSearch && stopAfter is not null ||
                    schedule.Certificate is not null || schedule.AdditionalResults is not null || schedule.DedicatedForwarding))
                throw new InvalidDataException("Alternate RAM architectures use the pinned RAM companion; scalar variants require interface-only constraints.");
            string? resume = optional.GetValueOrDefault("--resume-schedule");
            string? storePath = optional.GetValueOrDefault("--schedule-store");
            string? stagePath = optional.GetValueOrDefault("--stage-store");
            string? stageResume = optional.GetValueOrDefault("--resume-stage");
            string? memoryBirFormat = optional.GetValueOrDefault("--memory-bir-format");
            bool boundMemoryBir = memoryBirFormat is CSharpHlsProduceCommand.SnapshotBoundMemoryBirFormat or
                CSharpHlsProduceCommand.FrontendPinnedMemoryBirFormat;
            if (includePortLineage && (!boundMemoryBir ||
                !Digest(stageResume)))
                return new(CompilerOutcome.Refused, "RAM port lineage requires a pinned, snapshot-bound BIR checkpoint.", true);
            if (memoryBirFormat is not null &&
                (!boundMemoryBir || !pinnedRam || stagePath is null))
                throw new InvalidDataException("Snapshot-bound memory BIR requires an admitted RAM input and a private stage store.");
            if (stagePath is not null && schedule is null && parsed.RamTransition is null ||
                stageResume is not null && (stagePath is null || compare || resume is not null ||
                    !Digest(stageResume)))
                throw new InvalidDataException("Stage resume requires a pinned checkpoint, a private store and an admitted scheduled or RAM input.");
            if (storePath is not null && (schedule is null || stopAfter is CompilerStep.Bir or CompilerStep.Architecture) ||
                resume is not null && (storePath is null || compare || optional.ContainsKey("--schedule-circt") || !Digest(resume)))
                throw new InvalidDataException("Schedule resume requires an explicit store, pinned constraints and one schedule source.");
            if (transitionStage && (parsed.RamTransition is not null ||
                (parsed.PackedTransition is null ? transition is null || !Digest(parsed.ScalarRequestSha256)
                    : !clockedMlir || transition is not null)))
                throw new InvalidDataException("Expected a pinned clocked transition envelope.");
            if (!ranked && !transitionStage && !writeback && !guardedRamReplay && stopAfter is not null && (schedule is null && !(parsed.RamTransition is not null && stagePath is not null &&
                    stopAfter is CompilerStep.Bir or CompilerStep.Architecture or CompilerStep.Hwir) || unifiedResult ||
                optional.ContainsKey("--clocked-rtl") != (stopAfter == CompilerStep.Rtl) ||
                alternateArchitecture && !temporalSearch && (!pinnedRam || stopAfter is not (CompilerStep.Bir or CompilerStep.Architecture or CompilerStep.Hwir))))
                throw new InvalidDataException("A stage response requires a schedule or persisted RAM BIR, no publication format, and RTL only for the rtl stage.");
            if (schedule is not null && (parsed.PackedTransition is not null || parsed.RamTransition is not null ||
                transition is not null || isolatedRtl))
                throw new InvalidDataException("A retained schedule requires a scalar pinned root.");
            borrowed?.RequireIdentity(request.CaptureSha256, bridgeIdentity?.Snapshot, bridgeIdentity?.Graph);
            using HardwareBridgeStageRetention? retainedStages = borrowed ?? HardwareBridgeStageRetention.Open(optional, stagePath, requestSha256,
                request.CaptureSha256, bridgeIdentity?.Snapshot, bridgeIdentity?.Graph, _token);
            CompilerStageStore? checkpointStore = stagePath is null ? null : retainedStages is null
                ? new CompilerStageStore(stagePath)
                : new CompilerStageStore(stagePath, retainedStages.CommitRetained, retainedStages.OpenRetained)
                { FindWorkspaceCheckpoints = retainedStages.FindCheckpoints, RequireRetainedOwnership = true,
                    RenewRunLease = retainedStages.RenewRunLease };
            if (retainedStages is not null && optional.ContainsKey("--bridge-collect"))
                checkpointStore!.CollectRetainedCopies(retainedStages.WithRetained, _token);

            if (optional.TryGetValue("--packed-optimization", out string? packedOptimization) &&
                (packedOptimization is not ("baseline" or "intern" or "cse" or "pred" or "width" or "intern-cse" or "intern-cse-pred" or "combined" or "resource-shared" or "timing-balanced") || parsed.PackedTransition is null ||
                 format != "compilation-v1" || borrowed is not null || hasAnyPolicyOption))
                throw new InvalidDataException("Packed optimization requires a standalone direct packed compilation and a supported profile.");
            if (optional.TryGetValue("--register-lowering", out string? registerLowering) &&
                (registerLowering is not ("procedural" or "explicit-mux" or "byte-bank") || parsed.PackedTransition is null ||
                 format != "compilation-v1" || optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" ||
                 borrowed is not null || hasAnyPolicyOption))
                throw new InvalidDataException("Register lowering requires a standalone direct packed RTL compilation.");
            if (optional.TryGetValue("--materialization", out string? materialization) &&
                (materialization is not ("flat" or "hierarchical" or "debug") || parsed.PackedTransition is null ||
                 format != "compilation-v1" || optional.GetValueOrDefault("--clocked-rtl") != "CandidateOnly" ||
                 registerLowering is "explicit-mux" or "byte-bank" || borrowed is not null || hasAnyPolicyOption))
                throw new InvalidDataException("Hierarchical materialization requires a standalone direct packed RTL compilation with procedural registers.");
            using BoundedManagedWorkScheduler managedWork = new BoundedManagedWorkScheduler(1);
            BoundedRoslynHardwareFrontend frontend = new BoundedRoslynHardwareFrontend(parsed.Inputs);
            ClockedRegisterSystemVerilogEmitter emitter = new();
            Func<HwValidatedDesign, string> emitRtl = materialization == "debug" ? emitter.EmitDebug :
                materialization == "hierarchical" ? emitter.EmitHierarchical :
                registerLowering == "explicit-mux" ? emitter.EmitExplicitRegisterMux :
                registerLowering == "byte-bank" ? emitter.EmitByteBanked : emitter.Emit;
            HardwareCompiler domain = new HardwareCompiler(requestSha256, parsed.SnapshotDigest!, frontend, managedWork,
                emitRtl);
            if (parsed.RamTransition is { } ram)
            {
                bool emit = optional.TryGetValue("--clocked-rtl", out string? mode);
                if (isolatedRtl || optional.ContainsKey("--packed-state") || optional.ContainsKey("--packed-state-sha256") ||
                    emit && mode != "CandidateOnly")
                    throw new InvalidDataException("A bounded RAM request accepts only optional managed CandidateOnly RTL.");
                HardwareMemoryBirRequest memory = new HardwareMemoryBirRequest(ram.ToSource(request), intent.ModuleName, intent.SemanticId,
                    ram.ClockPort, ram.ReadDataPort, ram.InitialBytes, ram.AdditionalImagesByOrdinal(),
                    ram.AdditionalImages is { Count: > 0 } && ram.MemoryAliasing == "disjoint"
                        ? HardwareMemoryAliasing.Disjoint : HardwareMemoryAliasing.Unspecified, toolchain)
                {
                    SemanticSnapshotSha256 = memoryBirFormat is null ? null : parsed.SnapshotDigest!,
                    RequireFrontendInputPin = memoryBirFormat == CSharpHlsProduceCommand.FrontendPinnedMemoryBirFormat,
                    Receivers = ram.Receivers is null ? default : [.. ram.Receivers]
                };
                if (ram.Receivers is not null && checkpointStore is null)
                    throw new InvalidDataException("RAM receiver images require --stage-store for persisted execution.");
                // The straight 1R1W profile still supports larger images. Only cyclic
                // register banks are constrained by Studio's allocation readers.
                void RequirePublishedDepth(bool cyclic)
                {
                    if (cyclic && ram.InitialBytes.Length > RamAllocationPlan.MaximumPublishedBankElements)
                        throw new InvalidDataException("Cyclic RAM publication supports at most 16 bytes per bank. Larger register banks require the SDK.");
                }
                RequirePublishedDepth(variantSet || exactPublication || alternateArchitecture || architecture == "fsm");
                if (guardedRamReplay)
                    return await ReplayGuardedRamPairAsync(domain, memory, checkpointStore!,
                        optional["--ram-pair-pins"], optional["--ram-pair-pins-sha256"],
                        requestSha256, parsed.SnapshotDigest!, optional.GetValueOrDefault("--ram-pair-vectors"),
                        optional.GetValueOrDefault("--ram-pair-vectors-sha256"), guardedRamRtlPlan, guardedRamWriteProbe,
                        guardedRamCirctMlir, guardedRamCirctSv ? request : null,
                        guardedRamCirctSv ? inputSpec.Workspace : null, optional, guardedRamStateProbe, guardedRamIntentProbe).ConfigureAwait(false);
                if (writeback)
                {
                    string parentHwirCheckpoint = stageResume!.ToLowerInvariant();
                    string? writebackSelection = dedicatedFullBirWriteback ? "dedicated" : sharedWriteback ? architectureUnit : null;
                    RamWritebackCandidate written = (fullBirWriteback, sharedWriteback, birBoundWriteback, writebackPin) switch
                    {
                        (true, true, _, null) when sharedMappingWriteback => await domain.PipelineSharedRamWritebackHeaderFusionMappingAsync(memory,
                            checkpointStore!, parentHwirCheckpoint, architectureUnit!, _token).ConfigureAwait(false),
                        (true, true, _, { } pin) when sharedMappingWriteback => await domain.ReplaySharedRamWritebackHeaderFusionMappingAsync(memory,
                            checkpointStore!, parentHwirCheckpoint, architectureUnit!, pin, writebackHwirPin!, writebackMappingPin,
                            emit, _token).ConfigureAwait(false),
                        (true, _, _, null) when mappingWriteback => await domain.PipelineRamWritebackHeaderFusionMappingAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, _token).ConfigureAwait(false),
                        (true, _, _, { } pin) when mappingWriteback => await domain.ReplayRamWritebackHeaderFusionMappingAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, pin, writebackHwirPin!, writebackMappingPin, emit, _token).ConfigureAwait(false),
                        (true, true, _, null) when sharedHeaderFusionWriteback => await domain.PipelineSharedRamWritebackHeaderFusionAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, architectureUnit!, _token).ConfigureAwait(false),
                        (true, true, _, { } pin) when sharedHeaderFusionWriteback => await domain.ReplaySharedRamWritebackHeaderFusionAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, architectureUnit!, pin, writebackHwirPin!, emit, _token).ConfigureAwait(false),
                        (true, _, _, null) when headerFusionWriteback => await domain.PipelineRamWritebackHeaderFusionAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, _token).ConfigureAwait(false),
                        (true, _, _, { } pin) when headerFusionWriteback => await domain.ReplayRamWritebackHeaderFusionAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, pin, writebackHwirPin!, emit, _token).ConfigureAwait(false),
                        (true, _, _, null) => await domain.PipelineFullBirRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, writebackSelection!, emit, _token).ConfigureAwait(false),
                        (true, _, _, { } pin) => await domain.ReplayFullBirRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, writebackSelection!, pin.ToLowerInvariant(),
                            writebackHwirPin?.ToLowerInvariant(), emit, _token).ConfigureAwait(false),
                        (false, true, _, null) => await domain.PipelineSharedRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, architectureUnit!, emit, _token).ConfigureAwait(false),
                        (false, true, _, { } pin) => await domain.ReplaySharedRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, architectureUnit!, pin.ToLowerInvariant(),
                            writebackHwirPin?.ToLowerInvariant(), emit, _token).ConfigureAwait(false),
                        (false, false, true, null) => await domain.PipelineBirBoundRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, emit, _token).ConfigureAwait(false),
                        (false, false, true, { } pin) => await domain.ReplayBirBoundRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, pin.ToLowerInvariant(), emit, _token).ConfigureAwait(false),
                        (false, false, false, null) => await domain.PipelineCertifiedRamWritebackAsync(memory, checkpointStore!, parentHwirCheckpoint, "dedicated",
                            emit, _token).ConfigureAwait(false),
                        (false, false, false, { } pin) => await domain.ReplayCertifiedRamWritebackAsync(memory, checkpointStore!,
                            parentHwirCheckpoint, "dedicated", pin.ToLowerInvariant(), emit, _token).ConfigureAwait(false)
                    };
                    if (foldedPublication && written.Result.Outcome == CompilerOutcome.CandidateOnly)
                        return await PublishFoldedRtlAsync(written, request, parsed, requestSha256,
                            producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace, captureSupplements,
                            expectedManifest, missingManifest == "true").ConfigureAwait(false);
                    return WritebackStageResponse(written, foldedPublication ? CompilerStep.Rtl : stopAfter!.Value,
                        producerImageSha256, producerSourceSnapshotSha256,
                        birBoundWriteback, writebackSelection, fullBirWriteback, headerFusionWriteback, mappingWriteback,
                        writebackMappingPin, _token);
                }
                if (variantSet)
                {
                    if (ranked)
                        return await RankedAsync(domain, memory, checkpointStore!, intentV3!, stageResume!.ToLowerInvariant(),
                            optional["--ram-priorities"], requestSha256, parsed.SnapshotDigest!,
                            producerImageSha256, producerSourceSnapshotSha256).ConfigureAwait(false);
                    if (structuralReport)
                    {
                        if (intentV3 is not null)
                        {
                            if (foldedPrefix)
                                return await FoldedPrefixReportAsync(domain, memory, checkpointStore!, intentV3,
                                    stageResume!.ToLowerInvariant(), TimeSpan.FromMilliseconds(prefixBudget ??
                                        RamArchitectureIntent.MaximumSeconds * 1000), optional.GetValueOrDefault("--ram-cooperative-stop-file")).ConfigureAwait(false);
                            if (prefixBudget is int milliseconds)
                            {
                                RamSynthesisResult searchResult = await domain.SynthesizeRamAsync(memory, checkpointStore!, intentV3,
                                    stageResume!.ToLowerInvariant(), TimeSpan.FromMilliseconds(milliseconds), _token).ConfigureAwait(false);
                                if (searchResult.Report is { } completed)
                                    return StructuralReport(completed, intentV3, domain.MemoryMetrics,
                                        checkpointStore!.Metrics, includePortLineage, includeComparison);
                                if (searchResult.InterruptedIdentity is not null)
                                    return InterruptedRamSearch(searchResult, intentV3, includeComparison);
                                if (searchResult.Status == RamSynthesisStatus.Cancelled)
                                    return new(CompilerOutcome.Cancelled, JsonSerializer.Serialize(new
                                    { status = "Cancelled", publication = "NotRun", verification = "NotRun" }), true);
                                if (searchResult.Status == RamSynthesisStatus.SearchExhausted)
                                    return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                                    { status = "SearchExhausted", reasonCode = "timeBudgetExceeded", publication = "NotRun" }), true);
                                throw new InvalidDataException("RAM search did not return a structural or interrupted result.");
                            }
                            try
                            {
                                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                                RamExplorationReport architectureReport = await domain.ExploreRamArchitecturesAsync(memory, checkpointStore!,
                                    intentV3, stageResume?.ToLowerInvariant(), _token).ConfigureAwait(false);
                                if (foldedSearch)
                                {
                                    TimeSpan remaining = TimeSpan.FromSeconds(RamArchitectureIntent.MaximumSeconds) -
                                        System.Diagnostics.Stopwatch.GetElapsedTime(started);
                                    if (remaining <= TimeSpan.Zero)
                                        throw new TimeoutException("Folded RAM search exceeded its time budget.");
                                    System.Collections.Immutable.ImmutableArray<RamFoldedSearchRow> alternatives = await domain.ExploreFoldedRamAlternativesAsync(memory, checkpointStore!,
                                        architectureReport, remaining, _token).ConfigureAwait(false);
                                    return StructuralReport(architectureReport, intentV3, domain.MemoryMetrics,
                                        checkpointStore!.Metrics, includePortLineage, includeComparison, alternatives);
                                }
                                return StructuralReport(architectureReport, intentV3, domain.MemoryMetrics,
                                    checkpointStore!.Metrics, includePortLineage, includeComparison);
                            }
                            catch (TimeoutException)
                            {
                                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                                { status = "SearchExhausted", reasonCode = "timeBudgetExceeded", publication = "NotRun" }), true);
                            }
                        }
                        RamExplorationReport reportPayload = await domain.ExploreRamStructureAsync(memory, checkpointStore!,
                            stageResume?.ToLowerInvariant(), _token, capacities, capacitySearch, requestedBudget).ConfigureAwait(false);
                        object wireReport = format == "ram-structural-v2" ? new
                        {
                            schema = "circuitweave.ram-structural-exploration/v2",
                            status = reportPayload.Outcome.Disposition.ToString(),
                            reportPayload.RequestSha256, reportPayload.SnapshotSha256, reportPayload.BirCheckpointSha256,
                            reportPayload.BirSha256, reportPayload.Search, reportPayload.RequestedSelections, reportPayload.Budget,
                            reportPayload.Loop, reportPayload.Banks, reportPayload.Fields, reportPayload.Variants,
                            reportPayload.StructuralRows, reportPayload.Pareto, reportPayload.Objectives,
                            rejected = reportPayload.Infeasible.Select(row => new
                            {
                                row.Selection, row.Reason, reasonCode = row.SearchReason, row.Required, row.Available, row.IsLowerBound
                            }),
                            reportPayload.EvidenceScope, reportPayload.BudgetScope, reportPayload.Verification, reportPayload.Publication
                        } : reportPayload;
                        byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(wireReport,
                            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                        // The Host bounds the complete stdout record, including WriteLine.
                        if (reportBytes.Length > 8 * 1024 * 1024 - Encoding.UTF8.GetByteCount(Environment.NewLine))
                            throw new InvalidDataException("Structural RAM report exceeds its 8 MiB envelope.");
                        _token.ThrowIfCancellationRequested();
                        return new(reportPayload.Variants.IsEmpty ? CompilerOutcome.Refused : CompilerOutcome.CandidateOnly,
                            Encoding.UTF8.GetString(reportBytes));
                    }
                    string? setManifest = stopAfter is null
                        ? Path.Combine(Path.GetFullPath(inputSpec.Workspace), $"ram-variants-{requestSha256}.json")
                        : null;
                    string? previousSet = null;
                    if (setManifest is not null && File.Exists(setManifest))
                    {
                        for (string? item = setManifest; item is not null; item = Path.GetDirectoryName(item))
                            if (File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint))
                                throw new InvalidDataException("Linked RAM variant set.");
                        previousSet = Sha(await ReadRequestAsync(setManifest, _token, 8 * 1024 * 1024).ConfigureAwait(false));
                    }
                    RamVariantSearchResult exploration;
                    try
                    {
                        exploration = await domain.ExploreRamVariantsAsync(memory, checkpointStore!,
                            stageResume?.ToLowerInvariant(), _token, emitRtl: stopAfter is null,
                            capacities: capacities, search: capacitySearch, budget: requestedBudget).ConfigureAwait(false);
                    }
                    catch (RamVariantBackendException failure)
                    {
                        return ClockedFailure(failure.Failure, requestSha256, parsed.SnapshotDigest!, failure.BirCheckpoint,
                            failure.ArchitectureCheckpoint, failure.HwirCheckpoint, failure.Selection)
                            with { RamBatchFailure = failure };
                    }
                    System.Collections.Immutable.ImmutableArray<RamVariantCheckpoint> variants = exploration.Variants;
                    if (requestedBudget is not null)
                    {
                        // v5 publications require the base triple. A budget can remove any or all rows.
                        // Expose this capability through a distinct, stage-only response.
                        return new(variants.IsEmpty ? CompilerOutcome.Refused : CompilerOutcome.CandidateOnly,
                            JsonSerializer.Serialize(new
                            {
                                schema = RamExplorationCapabilities.Current.BudgetResponseSchema,
                                status = variants.IsEmpty ? "Infeasible" : "CandidateOnly",
                                requestSha256, snapshotSha256 = parsed.SnapshotDigest,
                                requestedBudget, capacitySearch, requestedChannels = capacities,
                                exploration.BirCheckpointSha256, exploration.BirSha256,
                                variants, exploration.Achieved, infeasible = exploration.Infeasible,
                                publication = "NotRun", verification = "NotRun"
                            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
                    }
                    List<JsonElement> publications = new List<JsonElement>(variants.Length);
                    Guid invocation = Guid.NewGuid();
                    string? setManifestSha256 = null;
                    using PendingRamGeneration pending = new PendingRamGeneration();
                    if (stopAfter is null)
                    {
                        string workspace = Path.GetFullPath(inputSpec.Workspace);
                        if ((File.GetAttributes(workspace) & FileAttributes.ReparsePoint) != 0)
                            throw new InvalidDataException("RAM variant set workspace cannot be a reparse point.");
                        string generation = pending.Create(workspace, invocation);
                        foreach (RamVariantCheckpoint item in variants)
                        {
                            _token.ThrowIfCancellationRequested();
                            CompilationResult<ClockedCompilationOutcome> variantOutcome = item.Candidate ?? throw new InvalidDataException("Missing RAM variant candidate.");
                            string suffix = item.Selection.Replace(',', '-');
                            string variantWorkspace = Path.Combine(generation, suffix);
                            DirectoryInfo folder = Directory.CreateDirectory(variantWorkspace);
                            if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
                                throw new InvalidDataException("RAM variant workspace cannot be a reparse point.");
                            CSharpHlsCompileResponse response = await PublishTransitionAsync(variantOutcome, null, [], request, parsed, requestSha256,
                                producerImageSha256, producerSourceSnapshotSha256, variantWorkspace, captureSupplements,
                                true, null, null, memoryBirCheckpointSha256: item.BirCheckpointSha256,
                                ramBirSha256: item.BirSha256, ramSharedOpcode: variantOutcome.Profile.Allocation!.Opcode,
                                architecturePin: item.ArchitectureCheckpointSha256, hwirPin: item.HwirCheckpointSha256,
                                publicationSuffix: suffix, isVariantSetChild: true).ConfigureAwait(false);
                            if (response.Publication != PublicationOutcome.Committed)
                            {
                                if (response.Publication == PublicationOutcome.CommitUnknown)
                                    pending.Complete(); // A published child pointer may already reference this generation.
                                return response;
                            }
                            publications.Add(ReadVariantPublication(response, item, requestSha256, parsed.SnapshotDigest!, variantWorkspace, _token));
                        }
                    }
                    var report = new
                    {
                        schema = CSharpHlsOpenRamVariantsCommand.CurrentSchema, status = "CandidateOnly", invocation,
                        capacities = variants.Skip(3).Select(item => item.Selection).ToArray(), capacitySearch,
                        infeasible = exploration.Infeasible.Select(x => new { x.Selection, x.Reason, x.Required }),
                        requestSha256, snapshotSha256 = parsed.SnapshotDigest, producerImageSha256,
                        producerSourceSnapshotSha256, companionSha256 = request.Companion.Sha256,
                        variants, publications, publication = stopAfter is null ? "Committed" : "NotRun", verification = "NotRun"
                    };
                    JsonSerializerOptions wire = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
                    if (setManifest is null)
                        return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(report, wire));

                    byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(report, wire);
                    setManifestSha256 = Sha(manifest);
                    string payload = JsonSerializer.Serialize(new { setManifest, setManifestSha256, report }, wire);
                    if (_authorizePublicationClaim is not null && !CSharpHlsProduceCommand.FitsCommittedFrame(payload, _useStreamReceipt))
                        throw new InvalidDataException("Core RAM set response exceeds the live receipt capacity.");
                    try
                    {
                        await CommitVariantSetAsync(setManifest, manifest, previousSet, _token).ConfigureAwait(false);
                    }
                    catch (CompilerPublicationUnconfirmedException error)
                    {
                        // The stable set may already point to these files. Reconciliation owns their lifetime.
                        pending.Complete();
                        return CSharpHlsPublicationService.UnconfirmedResponse(error);
                    }
                    pending.Complete();
                    return new(CompilerOutcome.CandidateOnly, payload, Publication: PublicationOutcome.Committed)
                    {
                        CommittedManifestSha256 = _authorizePublicationClaim is null ? null : setManifestSha256
                    };
                }
                if (exactPublication)
                {
                    RankedApproval? approval = rankedPublication ? await ReadRankedApprovalAsync(optional, requestSha256,
                        parsed.SnapshotDigest!, producerImageSha256, producerSourceSnapshotSha256,
                        stageResume!.ToLowerInvariant(), architectureUnit!).ConfigureAwait(false) : null;
                    (MemoryBirCheckpointResult? selected, CompilationResult<ClockedCompilationOutcome>? exact) = approval is null
                        ? await domain.CompileExactRamAsync(memory, checkpointStore!, stageResume!.ToLowerInvariant(),
                            RamStagedPolicy.Parse(architectureUnit)!.Value, _token).ConfigureAwait(false)
                        : await domain.CompileSelectedRamAsync(memory, checkpointStore!, approval.Selected, _token)
                            .ConfigureAwait(false);
                    if (approval is not null && exact.Outcome == CompilerOutcome.CandidateOnly &&
                        (exact.Profile.Candidate?.RtlSha256 != approval.RtlSha256 ||
                         exact.Invocation == approval.Invocation || exact.HwirSha256 != approval.Selected.HwirSha256 ||
                         exact.Profile.Execution?.Logical is not { } logical ||
                         !JsonElement.DeepEquals(approval.Banks, JsonSerializer.SerializeToElement(
                             logical.BankLayouts, JsonSerializerOptions.Web)) ||
                         !JsonElement.DeepEquals(approval.Loop, JsonSerializer.SerializeToElement(
                             logical.LoopBound, JsonSerializerOptions.Web)) ||
                         !JsonElement.DeepEquals(approval.ApprovedRow, JsonSerializer.SerializeToElement(
                             RamStructuralComparison.MeasureCandidate(exact, requestSha256, parsed.SnapshotDigest!, _token),
                             JsonSerializerOptions.Web))))
                        throw new InvalidDataException("Replay differs from the approved ranked implementation.");
                    return await PublishTransitionAsync(exact, null, [], request, parsed, requestSha256,
                        producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace, captureSupplements,
                        unifiedResult, schedule: null, scheduledRoots: null,
                        memoryBirCheckpointSha256: selected.BirCheckpointSha256, ramBirSha256: selected.BirSha256,
                        ramSharedOpcode: architectureUnit, architecturePin: selected.ArchitectureCheckpointSha256,
                        hwirPin: selected.CheckpointSha256, publicationSuffix: "ram-v2-" + selected.CheckpointSha256![..24], approval: approval,
                        expectedManifestSha256: expectedManifest, requireMissingManifest: missingManifest == "true", includeRamGraph: includeRamGraph)
                        .ConfigureAwait(false);
                }
                if (stopAfter is { } terminal)
                {
                    MemoryBirCheckpointResult saved = await domain.CompileMemoryBirAsync(memory, checkpointStore!,
                        stageResume?.ToLowerInvariant(), _token, terminal, architectureUnit,
                        selectCompatibleBir: alternateArchitecture).ConfigureAwait(false);
                    if (!saved.Validation.Accepted)
                        return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                        { status = "Refused", diagnostics = saved.Validation.Diagnostics }));
                    RequirePublishedDepth(saved.ReferenceState is not null);
                    if (alternateArchitecture && saved.ReferenceState is null)
                        throw new InvalidDataException("An explicit RAM FSM stage requires cyclic BIR.");
                    if (saved.Stages.Keys[^1].Step != terminal)
                        throw new InvalidDataException("Memory compiler stopped at a different stage.");
                    return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
                    {
                        schema = terminal == CompilerStep.Bir ? "circuitweave.memory-bir-stage-result/v1"
                            : "circuitweave.memory-stage-result/v1",
                        status = "CandidateOnly", stage = terminal.ToString(),
                        invocation = Guid.NewGuid(), requestSha256, snapshotSha256 = parsed.SnapshotDigest,
                        producerImageSha256, producerSourceSnapshotSha256, companionSha256 = request.Companion.Sha256,
                        saved.CheckpointSha256, saved.BirCheckpointSha256, saved.ArchitectureCheckpointSha256,
                        channelPools = saved.Allocation?.ChannelPools(),
                        hwirCanonicalDigest = saved.Validation.Validated?.CanonicalDigest, independentlyVerified = false,
                        saved.Stages, publication = "NotRun", verification = "NotRun"
                    }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
                }

                (MemoryBirCheckpointResult? checkpoint, CompilationResult<ClockedCompilationOutcome>? outcome) = await domain.CompileRamAsync(memory, emit, checkpointStore,
                    stageResume?.ToLowerInvariant(), architectureUnit, architecture == "fsm", alternateArchitecture,
                    _token).ConfigureAwait(false);
                RequirePublishedDepth(outcome.Profile.Allocation is not null || checkpoint?.ReferenceState is not null);
                return await PublishTransitionAsync(outcome, null, [], request, parsed, requestSha256,
                    producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace, captureSupplements,
                    unifiedResult, schedule: null, scheduledRoots: null,
                    memoryBirCheckpointSha256: checkpoint?.BirCheckpointSha256,
                    ramBirSha256: checkpoint?.BirSha256 ?? outcome.Profile.Allocation?.BirSha256,
                    ramSharedOpcode: architectureUnit, architecturePin: checkpoint?.ArchitectureCheckpointSha256,
                    hwirPin: checkpoint?.CheckpointSha256, includeRamGraph: includeRamGraph).ConfigureAwait(false);
            }
            async Task<CSharpHlsCompileResponse> InspectTransitionAsync(HwValidationResult clocked, bool emitClocked)
            {
                CompilationResult<ClockedCompilationOutcome> transitionResult = await domain.CompileAsync(new ClockedCompilationRequest(clocked, emitClocked), _token)
                    .ConfigureAwait(false);
                _token.ThrowIfCancellationRequested();
                if (transitionResult.Outcome != CompilerOutcome.CandidateOnly)
                    return ClockedFailure(transitionResult, requestSha256, parsed.SnapshotDigest!) with { TransitionStage = transitionResult };
                ClockedCandidate? candidate = transitionResult.Profile.Candidate;
                if (candidate is null || candidate.HwirSha256 != transitionResult.HwirSha256 ||
                    emitClocked != (candidate.RtlSha256 is not null) || transitionResult.ManifestSha256 is not null)
                    throw new InvalidDataException("Incomplete transition stage.");
                if (clockedMlir)
                {
                    string result = await ClockedResultAsync(transitionResult, candidate, request, requestSha256,
                        parsed.SnapshotDigest!, producerImageSha256, producerSourceSnapshotSha256,
                        inputSpec.Workspace, optional, clockedExport, clockedAuditedExport, null, _token)
                        .ConfigureAwait(false);
                    return new(CompilerOutcome.CandidateOnly, result) { TransitionStage = transitionResult };
                }
                string payload = JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.transition-stage-result/v1", status = "CandidateOnly",
                    stage = stopAfter.ToString(), transitionResult.Invocation, transitionResult.RequestSha256, transitionResult.SnapshotSha256,
                    parsed.ScalarRequestSha256, producerImageSha256, producerSourceSnapshotSha256,
                    transitionResult.HwirSha256, candidate.RtlSha256, transitionResult.Stages,
                    publication = "NotRun", verification = "NotRun"
                }, JsonSerializerOptions.Web);
                return new(CompilerOutcome.CandidateOnly, payload) { TransitionStage = transitionResult };
            }

            if (parsed.PackedTransition is { } direct)
            {
                bool emit = optional.TryGetValue("--clocked-rtl", out string? mode);
                if (isolatedRtl || optional.ContainsKey("--packed-state") || optional.ContainsKey("--packed-state-sha256") ||
                    emit && mode != "CandidateOnly")
                    throw new InvalidDataException("Direct packed transitions require CandidateOnly for RTL and reject packed-state overrides or scalar isolation.");
                HwSequentialClockIntent clock = new HwSequentialClockIntent(direct.ModuleName, direct.ClockPort, HwClockEdge.Rising,
                    new(direct.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, direct.ResetBits ?? string.Empty),
                    direct.EnablePort, null);
                HwValidationResult validation = frontend.ExtractPackedClockedTransition(
                    direct.Selection, direct.OutputPorts, direct.SemanticId, clock, toolchain,
                    request.SourceIdentity.Repository, request.SourceIdentity.Commit, out IReadOnlyList<ClockedStateWriteV1>? directWrites, _token,
                    registerControls: direct.RegisterControls, returnPort: direct.ReturnPort,
                    expectedReturnType: request.Root.ReturnType,
                    internConstants: packedOptimization is "intern" or "intern-cse" or "intern-cse-pred" or "combined" or "resource-shared" or "timing-balanced",
                    sharePureOperations: packedOptimization is "cse" or "intern-cse" or "intern-cse-pred" or "combined" or "resource-shared" or "timing-balanced",
                    simplifyPredicates: packedOptimization is "pred" or "intern-cse-pred" or "combined" or "resource-shared" or "timing-balanced",
                    narrowArithmetic: packedOptimization is "width" or "combined" or "resource-shared" or "timing-balanced",
                    shareArithmetic: packedOptimization == "resource-shared",
                    balancePredicates: packedOptimization == "timing-balanced");
                if (clockedMlir)
                    return await InspectTransitionAsync(validation, emit).ConfigureAwait(false);
                return await CompleteTransitionAsync(domain, validation, null, directWrites, request, parsed, requestSha256,
                    producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace, emit, captureSupplements, unifiedResult).ConfigureAwait(false);
            }
            byte[] companionBytes = Convert.FromBase64String(request.Companion.Base64);
            CSharpHlsCompanionSetV1 companionSet = parsed.Companions ??
                throw new InvalidDataException("Missing pinned companions.");
            IReadOnlyList<CSharpHlsUncompanionedIntentV1> discoveredIntents =
                CSharpHlsCompanionResolverV1.DiscoverUncompanionedIntents(parsed.Inputs, companionSet, _token);
            if (companionSet.Roots.Count + discoveredIntents.Count > CSharpHlsDesignIndexCodecV1.MaxRoots)
                throw new InvalidDataException("Companion roots and discovered hardware-intent methods exceed the publication root bound.");
            CSharpHlsCompanionRootV1 selectedRoot = parsed.SelectedRoot ??
                throw new InvalidDataException("Missing exact selected root.");
            CSharpHlsCompanionResolutionV1 resolution = CSharpHlsCompanionResolverV1.Resolve(
                companionBytes, parsed.SnapshotDigest!, request.SourceIdentity.Repository,
                request.SourceIdentity.Commit, parsed.Inputs, toolchain, _token);
            HardwareBindingEntry? selectedBinding = resolution.Bindings.SingleOrDefault(b => b.BindingId == selectedRoot.RootId);
            object[] rootResolution = (resolution.RootOutcomes ?? Array.Empty<CSharpHlsRootResolutionOutcomeV1>())
                .Select(o => (object)new { rootId = o.RootId,
                    symbolStatus = o.Code is "CWHLS1202" or "CWHLS1203" ? "NeedsContract" : o.Status,
                    code = o.Code, message = BoundMessage(o.Message),
                    sourcePath = o.SourcePath, start = o.Start, length = o.Length,
                    selected = o.RootId == selectedRoot.RootId })
                .Concat(discoveredIntents.Select(o => (object)new { rootId = o.RootId,
                    symbolStatus = "NeedsContract", code = o.Code,
                    message = BoundMessage(o.Code == "CWHLS1203"
                        ? "HwIgnore requires a non-empty explicit reason; the declaration remains visible: " + o.MetadataType + "." + o.Member
                        : o.IntentAttribute.Contains("HwIgnore", StringComparison.Ordinal)
                            ? "HwIgnore exclusion remains visible with reason: " + o.IgnoreReason
                            : "Explicit " + o.IntentAttribute + " hardware intent has no exact companion; a profile-specific contract is required."),
                    sourcePath = o.SourcePath, start = (int?)o.DeclarationStart, length = (int?)o.DeclarationLength,
                    selected = false })).ToArray();
            if (selectedBinding is null)
            {
                return new(CompilerOutcome.NeedsContract, JsonSerializer.Serialize(new { status = "NeedsContract", code = resolution.RootOutcomes?
                    .SingleOrDefault(o => o.RootId == selectedRoot.RootId)?.Code ?? resolution.Code,
                    selectedRoot = selectedRoot.RootId, rootResolution, diagnostics = resolution.Diagnostics }));
            }
            PackedStateSelectionV1? packed = ReadPackedState(optional, transition is not null, ref captureSupplements);
            bool emitClocked = optional.TryGetValue("--clocked-rtl", out string? clockedMode);
            if (emitClocked && ((transition is null && schedule is null) || clockedMode != "CandidateOnly" || isolatedRtl))
                throw new InvalidDataException("Clocked RTL requires CandidateOnly and an explicit transition or retained schedule without scalar isolation options.");
            if (transition is not null)
            {
                if (isolatedRtl) throw new InvalidDataException("Prototype CIRCT isolation supports scalar requests only.");
                HwValidationResult clocked = frontend.ExtractClockedTransition(
                    transition, companionSet, resolution, selectedRoot.RootId, toolchain, out IReadOnlyList<ClockedStateWriteV1>? writes, _token, packedState: packed);
                if (transitionStage)
                    return await InspectTransitionAsync(clocked, emitClocked).ConfigureAwait(false);
                return await CompleteTransitionAsync(domain, clocked, transition, writes, request, parsed, requestSha256,
                    producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace, emitClocked, captureSupplements, unifiedResult).ConfigureAwait(false);
            }
            HardwareBindingEntry binding = selectedBinding;
            HardwareSourceRequest sourceRequest = parsed.Inputs.CreateRequest(toolchain, parsed.RootSelector!);
            if (schedule is not null)
            {
                List<ScheduleRootSource> sources = new List<ScheduleRootSource>
                    { new(sourceRequest, binding) };
                HashSet<string> roots = new HashSet<string>(StringComparer.Ordinal) { selectedRoot.RootId };
                foreach (ScheduledOutput additional in schedule.AdditionalResults ?? [])
                {
                    _token.ThrowIfCancellationRequested();
                    if (!roots.Add(additional.RootId) ||
                        companionSet.Roots.SingleOrDefault(r => r.RootId == additional.RootId) is not { } root ||
                        resolution.Bindings.SingleOrDefault(b => b.BindingId == root.RootId) is not { } other ||
                        root.ResultWidth != additional.ResetBits.Length)
                        throw new InvalidDataException("Additional result needs a distinct resolved companion with matching reset width.");
                    string selector = root.MetadataType + "." + root.Member + "(" +
                        string.Join(",", root.ParameterTypes) + "):" + root.ReturnType;
                    sources.Add(new(parsed.Inputs.CreateRequest(toolchain, selector),
                        other));
                }

                if ((dualElastic || consumeRoot is not null) && sources.Count != 1)
                    throw new InvalidDataException("Dual elastic workers require one exact source root.");
                string? checkpointAddress = stageResume?.ToLowerInvariant();
                HardwareSemanticGraph graph;
                if (elasticPin is not null)
                {
                    (graph, checkpointAddress) = await domain.ResumeElasticParentAsync([.. sources], checkpointStore!,
                        elasticPin.ToLowerInvariant(), optional["--elastic-module"], outputStages, schedule.Certificate,
                        _token).ConfigureAwait(false);
                    // The pinned certificate, if supplied, matched the recovered
                    // parent. Only that parent supplies the schedule on replay.
                    schedule = schedule with { Certificate = null };
                }
                else graph = compatibleBir is not null
                    ? ((await domain.FindScalarBirAsync([.. sources], checkpointStore!, compatibleBir, _token).ConfigureAwait(false))
                        ?? throw new InvalidDataException("No retained scalar BIR matches the supplied stage keys. Fresh admission required.")).Graph
                    : checkpointAddress is null
                    ? await domain.AnalyzeAsync([.. sources], _token).ConfigureAwait(false)
                    : await domain.AnalyzeAsync([.. sources], checkpointStore!, checkpointAddress, _token).ConfigureAwait(false);
                if (alternateArchitecture)
                {
                    bool emitAlternate = optional.TryGetValue("--clocked-rtl", out string? alternateMode);
                    if (emitAlternate && alternateMode != "CandidateOnly" || isolatedRtl ||
                        optional.ContainsKey("--packed-state") || optional.ContainsKey("--packed-state-sha256"))
                        throw new InvalidDataException("Temporal and FSM variants accept only optional managed CandidateOnly RTL.");
                    HardwareScheduleRequest interfaceConstraints = new HardwareScheduleRequest(schedule.RequestSha256,
                        schedule.ClockPort, schedule.ResetPort, schedule.EnablePort, schedule.OutputResetBits,
                        0, [], [], []);
                    HardwareVariantRequest interfaceVariantRequest = new HardwareVariantRequest(interfaceConstraints,
                        schedule.ModuleName, request.Intent.SemanticId, parsed.SnapshotDigest!,
                        new HwTargetDescription(request.Target.Name, request.Target.Family, request.Target.Backend,
                            ToolchainDigest: request.Toolchain.CirctExecutableSha256),
                        producerImageSha256, producerSourceSnapshotSha256,
                        "CandidateOnly", emitAlternate, null);
                    HardwareClockedVariantSelection selector = new HardwareClockedVariantSelection(
                        architecture == "temporal" ? HardwareClockedVariantKind.Temporal : HardwareClockedVariantKind.TransactionFsm,
                        architectureUnit);
                    HardwareVariantCompiler clockedCompiler = domain.Variants(null);
                    if (temporalSearch)
                        return await TemporalAsync(clockedCompiler, graph, interfaceVariantRequest, temporalEdges!.Value,
                            optional["--schedule-sha256"].ToLowerInvariant()).ConfigureAwait(false);
                    CompilationResult<ClockedCompilationOutcome> outcome = (await clockedCompiler.CompileArchitectureAsync(graph, interfaceVariantRequest,
                        selector, _token).ConfigureAwait(false)).Clocked!;
                    return await PublishScalarClockedVariantAsync(outcome, graph, request, parsed, requestSha256,
                        producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace,
                        [.. captureSupplements, scheduleArtifact!]).ConfigureAwait(false);
                }
                HardwareScheduleRequest constraints = new HardwareScheduleRequest(schedule.RequestSha256, schedule.ClockPort,
                    schedule.ResetPort, schedule.EnablePort, schedule.OutputResetBits, schedule.PeriodPicoseconds,
                    [.. schedule.Timing], [.. schedule.Resources], [.. schedule.AdditionalResults ?? []]);
                bool automatic = optional.TryGetValue("--schedule-circt", out string? toolDirectory);
                async Task<ScheduleCertificate> Solve(ScheduleProblemInput problem, CancellationToken ct)
                {
                    if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(toolDirectory!) ||
                        !Path.IsPathFullyQualified(inputSpec.Workspace) || !Directory.Exists(inputSpec.Workspace))
                        throw new InvalidDataException("CIRCT scheduling needs a pinned Linux tool directory and absolute workspace.");
                    CSharpHlsScheduleV1 plan = await CSharpHlsScheduling.ScheduleProblemAsync(problem, toolDirectory!,
                        inputSpec.Workspace, dedicatedPipeline: true, cancellationToken: ct).ConfigureAwait(false);
                    return plan.Certificate;
                }
                HardwareVariantCompiler compiler = domain.Variants(
                    automatic ? Solve : null, storePath is null ? null : new ScheduleStageStore(storePath),
                    resume?.ToLowerInvariant(), checkpointStore, checkpointAddress);
                FixedPointMultiplyAdmission? numericAdmission = fixedPointMul
                    ? FixedPointMultiplyProfile.Admit(graph, fixedProfile!, fixedFraction, _token) : null;
                HardwareVariantRequest variantRequest = new HardwareVariantRequest(constraints, schedule.ModuleName,
                    request.Intent.SemanticId, parsed.SnapshotDigest!, new HwTargetDescription(request.Target.Name,
                        request.Target.Family, request.Target.Backend, ToolchainDigest: request.Toolchain.CirctExecutableSha256),
                    producerImageSha256, producerSourceSnapshotSha256,
                    "CandidateOnly", emitClocked, schedule.Certificate, schedule.DedicatedForwarding, stopAfter);
                CompilationResult<HardwareVariantResult> variant;
                CompilationResult<HardwareVariantResult>? alternate = null;
                if (compare)
                {
                    List<CompilationResult<HardwareVariantResult>> results = new List<CompilationResult<HardwareVariantResult>>(2);
                    await foreach (CompilationResult<HardwareVariantResult>? item in compiler.CompileVariantsAsync(graph,
                        [variantRequest, variantRequest with { DedicatedForwarding = !schedule.DedicatedForwarding }],
                        _token).ConfigureAwait(false))
                    {
                        if (item.Outcome != CompilerOutcome.CandidateOnly || item.Profile.Candidate is null)
                            return ClockedFailure(item, requestSha256, parsed.SnapshotDigest!);
                        results.Add(item);
                    }
                    variant = results[0];
                    alternate = results[1];
                    System.Collections.Immutable.ImmutableArray<CompilerStep> invalidated = variant.Profile.Stages.InvalidatedBy(alternate.Profile.Stages);
                    if (!invalidated.SequenceEqual(variant.Profile.Stages.Keys
                            .Where(key => key.Step is CompilerStep.Architecture or CompilerStep.Hwir or CompilerStep.Rtl).Select(key => key.Step)) ||
                        variant.Profile.ArchitectureId == alternate.Profile.ArchitectureId ||
                        variant.Profile.Certificate != alternate.Profile.Certificate ||
                        variant.Invocation == alternate.Invocation)
                        throw new InvalidDataException("Forwarding variants must differ under one verified schedule.");
                }
                else if (compatible)
                    variant = await compiler.CompileCompatibleAsync(graph, variantRequest, _token).ConfigureAwait(false);
                else variant = (await compiler.CompileArchitectureAsync(graph, variantRequest,
                    new(HardwareClockedVariantKind.FixedPipeline), _token).ConfigureAwait(false)).Scheduled!;
                // A failed fixed core has no wrapper. Return its issued stage evidence
                // and HWIR checkpoint through the same bounded envelope as scalar v2.
                if (stageV2 || persistentElastic && variant.Outcome is CompilerOutcome.BackendFailed or CompilerOutcome.Refused)
                {
                    _token.ThrowIfCancellationRequested();
                    CompilerStageResult stageResult = variant.OpenStageResult(stopAfter!.Value, requestSha256, parsed.SnapshotDigest!,
                        checkpointStore is not null);
                    if (compatibleBir is not null)
                    {
                        ScalarResumePrefix returnedPrefix = ScalarResumePrefix.FromStages(stageResult.Graph);
                        if (returnedPrefix.SemanticStageSha256 != compatibleBir.Dependencies[0] ||
                            returnedPrefix.BirStageSha256 != compatibleBir.Digest ||
                            scheduleArtifact!.Sha256 != optional.GetValueOrDefault("--schedule-sha256")?.ToLowerInvariant())
                            throw new InvalidDataException("Resumed stage differs from the approved prefix or schedule input.");
                    }
                    return ScalarStageResponse(stageResult, graph, scheduleArtifact!.Sha256,
                        producerImageSha256, producerSourceSnapshotSha256, scalarMapping ? format : null);
                }
                if (stopAfter is { } stage && variant.Outcome == CompilerOutcome.CandidateOnly)
                {
                    _token.ThrowIfCancellationRequested();
                    variant.RequireStageStop(stage, requestSha256, parsed.SnapshotDigest!, checkpointStore is not null);
                    alternate?.RequireStageStop(stage, requestSha256, parsed.SnapshotDigest!, checkpointStore is not null);
                    if (consumeRoot is not null)
                    {
                        if (stage != CompilerStep.Rtl || format != "elastic-v1" || sources.Count != 1)
                            throw new InvalidDataException("FG-DUAL-ELASTIC: Expected one fixed RTL root.");
                        return await consumeRoot(domain, variant).ConfigureAwait(false);
                    }
                    if (numericAdmission is not null)
                        return await FixedPointMulResultAsync(numericAdmission, variant, graph, scheduleArtifact!.Sha256,
                            producerImageSha256, producerSourceSnapshotSha256, _token, numericVectors ? optional : null,
                            fixedPointMlir, fixedPointSv, fixedPointPair, request.Toolchain, inputSpec.Workspace).ConfigureAwait(false);
                    if (dualElastic)
                        return await DualElasticResultAsync(domain, variant, optional["--elastic-module"], outputStages,
                            graph.SemanticId, graph.BirId, scheduleArtifact!.Sha256, producerImageSha256,
                            producerSourceSnapshotSha256, _token, inspectDual || dualLineage ? optional : null).ConfigureAwait(false);
                    if (elastic)
                        return await ElasticResultAsync(domain, variant, optional["--elastic-module"], outputStages,
                            graph.SemanticId, graph.BirId, scheduleArtifact!.Sha256, producerImageSha256,
                            producerSourceSnapshotSha256, persistentElastic ? checkpointStore : null,
                            elasticPin?.ToLowerInvariant(), _token, elasticTracePath, elasticTraceSha256, elasticCirctCore, optional.GetValueOrDefault("--elastic-core-check-report"),
                            optional.GetValueOrDefault("--elastic-core-check-report-sha256"),
                            elasticCoreSv ? optional : null, elasticCoreSv ? request.Toolchain : null,
                            elasticCoreSv ? inputSpec.Workspace : null).ConfigureAwait(false);
                    var report = new
                    {
                        schema = "circuitweave.compiler-stage-result/v1",
                        status = variant.Outcome.ToString(), stage = stage.ToString(), variant.Invocation,
                        variant.RequestSha256, variant.SnapshotSha256, graph.SemanticId, graph.BirId,
                        variant.Profile.CheckpointSha256,
                        scheduleInputSha256 = scheduleArtifact!.Sha256, producerImageSha256,
                        producerSourceSnapshotSha256, companionSha256 = request.Companion.Sha256,
                        variant.Profile.ArchitectureId, variant.Profile.Stages, variant.Profile.Certificate,
                        schedule.DedicatedForwarding, variant.Profile.ForwardingRegisters,
                        alternative = alternate is null ? null : new
                        {
                            alternate.Invocation, alternate.Profile.ArchitectureId, alternate.HwirSha256,
                            scheduleSha256 = alternate.Profile.Stages.Keys.Single(k => k.Step == CompilerStep.Schedule).Digest,
                            rtlSha256 = alternate.Profile.Candidate?.RtlSha256,
                            dedicatedForwarding = !schedule.DedicatedForwarding, alternate.Profile.ForwardingRegisters
                        },
                        variant.HwirSha256, rtlSha256 = variant.Profile.Candidate?.RtlSha256,
                        publication = "NotRun", verification = "NotRun", independentlyVerified = false
                    };
                    byte[] payload = JsonSerializer.SerializeToUtf8Bytes(report,
                        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                    if (payload.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - 2)
                        throw new InvalidDataException("Stage report exceeds the output budget.");
                    return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(payload));
                }
                if (variant.Outcome != CompilerOutcome.CandidateOnly)
                    return ClockedFailure(variant, requestSha256, parsed.SnapshotDigest!);
                if (schedule.Certificate is null)
                {
                    schedule = schedule with { Schema = "circuitweave.retained-schedule/v1", Certificate = variant.Profile.Certificate };
                    byte[] retained = JsonSerializer.SerializeToUtf8Bytes(schedule,
                        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                    if (retained.Length > 1024 * 1024)
                        throw new InvalidDataException("Automatic schedule exceeds the retained artifact limit.");
                    captureSupplements = [.. captureSupplements, scheduleArtifact!];
                    scheduleArtifact = new("retained-schedule", StudioArtifactKind.CandidateRunProvenance,
                        "retained-schedule.json", retained, Sha(retained));
                }
                return await PublishTransitionAsync(variant, null, [], request, parsed, requestSha256,
                    producerImageSha256, producerSourceSnapshotSha256, inputSpec.Workspace,
                    [.. captureSupplements, scheduleArtifact!], unifiedResult, schedule, variant.Profile.Roots,
                    graph, includeFixedBindings: includeFixedBindings, includeScheduledGraph: includeStudioGraph).ConfigureAwait(false);
            }

            CompilationResult<HardwareRootCompilation> primary = await domain.CompileAsync(sourceRequest, binding, _token).ConfigureAwait(false);
            HardwareFrontendResult result = primary.Profile.Frontend;
            if (primary.Outcome == CompilerOutcome.NeedsContract)
            {
                return new(CompilerOutcome.NeedsContract, JsonSerializer.Serialize(new { status = "NeedsContract", code = "CWHLS2001",
                    diagnostics = result.Admission.Diagnostics, snapshotDigest = parsed.SnapshotDigest, rootResolution }));
            }
            HwValidationResult validated = primary.Profile.Validation!;
            if (!validated.Accepted || validated.Validated is null)
            {
                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2002", diagnostics = validated.Diagnostics }));
            }
            CSharpHlsRtlAttemptV1 rtlAttempt = isolatedRtl
                ? await DispatchPrototypeRtlAsync(validated.Validated, optional, request.Toolchain, requestSha256,
                    selectedRoot.SourceSha256.ToLowerInvariant(), binding.Source.SymbolDigest!, parsed,
                    producerImageSha256, producerSourceSnapshotSha256).ConfigureAwait(false)
                : EmitSelectedRootRtl(validated.Validated, request.Toolchain);
            if (isolatedRtl && rtlAttempt.IsolationCandidateStatus != "CandidateOnly")
            {
                _token.ThrowIfCancellationRequested();
                string hwirSha256 = primary.ArtifactSha("root-design");
                if (rtlAttempt.Status == "BackendFailed")
                    return BackendFailure(primary.Invocation, requestSha256, parsed.SnapshotDigest!, hwirSha256,
                        null, null, null, [new(rtlAttempt.Code, HwDiagnosticSeverity.Error, rtlAttempt.Message)]);
                return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
                {
                    status = "Refused", code = rtlAttempt.Code, message = BoundMessage(rtlAttempt.Message),
                    requestSha256, snapshotSha256 = parsed.SnapshotDigest, producerImageSha256,
                    producerSourceSnapshotSha256, invocation = primary.Invocation, hwirSha256,
                    publication = "NotRun", verification = "NotRun"
                }), true);
            }
            Dictionary<string, HardwareBindingEntry> bindingById = resolution.Bindings.ToDictionary(b => b.BindingId, StringComparer.Ordinal);
            Dictionary<string, CSharpHlsRootResolutionOutcomeV1> symbolOutcomeById = (resolution.RootOutcomes ?? Array.Empty<CSharpHlsRootResolutionOutcomeV1>())
                .ToDictionary(o => o.RootId, StringComparer.Ordinal);
            List<CSharpHlsDesignIndexEntryV1> designIndexEntries = [];
            List<StudioSupplementArtifact> designArtifacts = [];
            if (rtlAttempt.AdditionalSupplements is { } isolatedSupplements)
                designArtifacts.AddRange(isolatedSupplements);
            Dictionary<string, CSharpHlsRtlAttemptV1> rootRtlAttempts = new(StringComparer.Ordinal);
            Dictionary<string, HwValidatedDesign> rootValidatedDesigns = new(StringComparer.Ordinal);
            Dictionary<string, IReadOnlyList<string>> rootSourceDependencies = new(StringComparer.Ordinal)
            {
                [binding.BindingId] = result.OwnedBodySourcePaths ?? []
            };
            foreach (CSharpHlsCompanionRootV1 companionRoot in companionSet.Roots.OrderBy(r => r.RootId, StringComparer.Ordinal))
            {
                _token.ThrowIfCancellationRequested();
                if (!bindingById.TryGetValue(companionRoot.RootId, out HardwareBindingEntry? rootBinding))
                {
                    CSharpHlsRootResolutionOutcomeV1 symbolOutcome = symbolOutcomeById[companionRoot.RootId];
                    bool needsContract = symbolOutcome.Code is "CWHLS1202" or "CWHLS1203";
                    designIndexEntries.Add(new(companionRoot.RootId, needsContract ? "NeedsContract" : "Refused",
                        symbolOutcome.Code, BoundMessage(symbolOutcome.Message),
                        null, companionRoot.SourcePath, companionRoot.SourceSha256, companionRoot.DeclarationStart,
                        companionRoot.DeclarationLength, companionRoot.ModuleName, null, null, null, null,
                        Diagnostics: [new(symbolOutcome.Code, needsContract ? "Warning" : "Error", BoundMessage(symbolOutcome.Message),
                            symbolOutcome.SourcePath ?? companionRoot.SourcePath,
                            symbolOutcome.Start ?? companionRoot.DeclarationStart,
                            symbolOutcome.Length ?? companionRoot.DeclarationLength)],
                        SourceHwirMappings: []));
                    continue;
                }

                CompilationResult<HardwareRootCompilation> rootCompilation = primary;
                HardwareFrontendResult rootResult;
                HwValidatedDesign rootValidated;
                if (rootBinding.BindingId == binding.BindingId)
                {
                    rootResult = result;
                    rootValidated = validated.Validated;
                }
                else
                {
                    string selector = rootBinding.Source.Type + "." + rootBinding.Source.Member + "(" +
                        string.Join(",", rootBinding.Source.ParameterTypes) + "):" + rootBinding.Source.ReturnType;
                    HardwareSourceRequest rootRequest = parsed.Inputs.CreateRequest(toolchain, selector);
                    CompilationResult<HardwareRootCompilation> secondary = await domain.CompileAsync(rootRequest, rootBinding, _token).ConfigureAwait(false);
                    rootCompilation = secondary;
                    rootResult = secondary.Profile.Frontend;
                    rootSourceDependencies[companionRoot.RootId] = rootResult.OwnedBodySourcePaths ?? [];
                    if (secondary.Outcome == CompilerOutcome.NeedsContract)
                    {
                        string detail = string.Join(" | ", rootResult.Admission.Diagnostics.Take(
                            CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot).Select(d => d.Message));
                        CSharpHlsDesignDiagnosticV1[] diagnostics = BoundDiagnostics(rootResult.Admission.Diagnostics, out bool admissionDiagnosticsTruncated);
                        designIndexEntries.Add(new(companionRoot.RootId, "NeedsContract", "CWHLS2001",
                            BoundMessage(detail), rootBinding.Source.SymbolDigest, companionRoot.SourcePath,
                            companionRoot.SourceSha256, companionRoot.DeclarationStart, companionRoot.DeclarationLength,
                            companionRoot.ModuleName, null, null, null, null,
                            Diagnostics: diagnostics, DiagnosticsTruncated: admissionDiagnosticsTruncated,
                            SourceHwirMappings: []));
                        continue;
                    }
                    HwValidationResult rootValidation = secondary.Profile.Validation!;
                    if (!rootValidation.Accepted || rootValidation.Validated is null)
                    {
                        string detail = string.Join(" | ", rootValidation.Diagnostics.Take(
                            CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot).Select(d => d.Message));
                        CSharpHlsDesignDiagnosticV1[] diagnostics = BoundDiagnostics(rootValidation.Diagnostics, out bool validationDiagnosticsTruncated);
                        designIndexEntries.Add(new(companionRoot.RootId, "Refused", "CWHLS2002",
                            BoundMessage(detail), rootBinding.Source.SymbolDigest, companionRoot.SourcePath,
                            companionRoot.SourceSha256, companionRoot.DeclarationStart, companionRoot.DeclarationLength,
                            companionRoot.ModuleName, null, null, null, null,
                            Diagnostics: diagnostics, DiagnosticsTruncated: validationDiagnosticsTruncated,
                            SourceHwirMappings: []));
                        continue;
                    }
                    rootValidated = rootValidation.Validated;
                }

                CSharpHlsRtlAttemptV1 rootRtlAttempt = rootBinding.BindingId == binding.BindingId
                    ? rtlAttempt : EmitSelectedRootRtl(rootValidated, request.Toolchain);
                rootRtlAttempts[companionRoot.RootId] = rootRtlAttempt;
                rootValidatedDesigns[companionRoot.RootId] = rootValidated;
                (byte[]? canonicalHwir, string? canonicalHwirSha256) = rootCompilation.CopyRootArtifact(requestSha256, parsed.SnapshotDigest!);
                (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) sourceHwirMap =
                    BuildSourceHwirMappings(request, rootValidated, rootResult.SourceMaps, canonicalHwir, canonicalHwirSha256,
                    new CSharpHlsSourceHwirRootIdentityV1(companionRoot.SourcePath,
                        companionRoot.SourceSha256, companionRoot.DeclarationStart, companionRoot.DeclarationLength,
                        rootBinding.Source.Type + "." + rootBinding.Source.Member,
                        rootBinding.Source.SymbolDigest ?? string.Empty));
                string rootArtifactSuffix = Sha(System.Text.Encoding.UTF8.GetBytes(companionRoot.RootId))[..32];
                string rootArtifactId = "csharp-hls-design-" + rootArtifactSuffix;
                string rootArtifactFile = rootArtifactId + ".hwir.json";
                string artifactSha = canonicalHwirSha256;
                designArtifacts.Add(new(rootArtifactId, StudioArtifactKind.HardwareIr, rootArtifactFile,
                    canonicalHwir, artifactSha));
                designIndexEntries.Add(new(companionRoot.RootId, "CandidateHwirPublished", "CWHLS0000", "Scalar HWIR candidate validated.",
                    rootBinding.Source.SymbolDigest, companionRoot.SourcePath, companionRoot.SourceSha256,
                    companionRoot.DeclarationStart, companionRoot.DeclarationLength, companionRoot.ModuleName,
                    rootArtifactId, artifactSha, artifactSha, rootValidated.CanonicalDigest,
                    Diagnostics: BoundDiagnostics(rootValidated.Diagnostics, out bool publishedDiagnosticsTruncated),
                    DiagnosticsTruncated: publishedDiagnosticsTruncated,
                    SourceHwirMappingStatus: sourceHwirMap.Status, SourceHwirMappings: sourceHwirMap.Rows,
                    SourceHwirMappingsOmitted: sourceHwirMap.Omitted));
            }
            string? backendRootId = rootRtlAttempts.TryGetValue(binding.BindingId,
                    out CSharpHlsRtlAttemptV1? defaultRtlAttempt) &&
                defaultRtlAttempt.Status == "CandidateOnly" && defaultRtlAttempt.Backend is not null
                    ? binding.BindingId : null;
            List<StudioSupplementArtifact> rtlSupplements = [];
            foreach ((string rootId, CSharpHlsRtlAttemptV1 attempt) in rootRtlAttempts
                .Where(pair => pair.Value.Status == "CandidateOnly" && pair.Value.Backend is not null)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (rootId == backendRootId) continue;
                RtlSourceFile rtlFile = attempt.Backend!.Files.Single();
                byte[] rtlBytes = System.Text.Encoding.UTF8.GetBytes(rtlFile.Content);
                string artifactId = RtlSupplementArtifactId(rootId);
                rtlSupplements.Add(new(artifactId, StudioArtifactKind.SystemVerilog,
                    artifactId + ".sv", rtlBytes, Sha(rtlBytes)));
            }
            bool anyRtlCandidate = rootRtlAttempts.Values.Any(a => a.Status == "CandidateOnly" && a.Backend is not null);
            bool anyRtlRefusal = rootRtlAttempts.Values.Any(a => a.Status == "Refused");
            string stageRtlMessage = anyRtlCandidate
                ? $"Pinned firtool emitted candidate RTL for {rootRtlAttempts.Values.Count(a => a.Status == "CandidateOnly")} independent roots; source locations are candidate metadata."
                : anyRtlRefusal
                    ? "Pinned firtool refused all attempted scalar roots; validated HWIR remains published."
                    : rtlAttempt.IsolationCandidateStatus is { } isolatedStatus
                        ? $"Isolated firtool emitted a {isolatedStatus} artifact; ordinary RTL evidence remains {rtlAttempt.Status}."
                    : "No qualified firtool execution was available; RTL was not run.";
            for (int i = 0; i < designIndexEntries.Count; i++)
            {
                CSharpHlsDesignIndexEntryV1 entry = designIndexEntries[i];
                if (rootRtlAttempts.TryGetValue(entry.RootId, out CSharpHlsRtlAttemptV1? rootRtl))
                {
                    bool hasRtl = rootRtl.Status == "CandidateOnly" && rootRtl.Backend is not null;
                    string? artifactId = hasRtl
                        ? entry.RootId == backendRootId ? "rtl-000" : RtlSupplementArtifactId(entry.RootId)
                        : null;
                    string? artifactSha = !hasRtl ? null : entry.RootId == backendRootId
                        ? rootRtl.Backend!.Files.Single().Sha256
                        : rtlSupplements.Single(a => a.Id == artifactId).Sha256;
                    designIndexEntries[i] = entry with
                    {
                        RtlStatus = rootRtl.Status,
                        RtlMapping = "Unmapped",
                        RtlArtifactId = artifactId,
                        RtlArtifactSha256 = artifactSha,
                        RtlCode = rootRtl.Code,
                        RtlMessage = BoundMessage(rootRtl.Message),
                        Message = BoundMessage("Scalar HWIR candidate validated; RTL status: " + rootRtl.Status + ".")
                    };
                }
                else if (entry.RtlCode == "CWHLS2100")
                    designIndexEntries[i] = entry with
                    {
                        RtlCode = "CWHLS2102",
                        RtlMessage = "RTL was not attempted for this non-default root."
                    };
            }
            foreach (CSharpHlsUncompanionedIntentV1 discovered in discoveredIntents)
            {
                string message = discovered.Code == "CWHLS1203"
                    ? BoundMessage("HwIgnore requires a non-empty explicit reason; the declaration remains visible: " + discovered.MetadataType + "." + discovered.Member)
                    : BoundMessage(discovered.IntentAttribute.Contains("HwIgnore", StringComparison.Ordinal)
                        ? "HwIgnore exclusion remains visible with reason: " + discovered.IgnoreReason
                        : "Explicit " + discovered.IntentAttribute + " hardware intent has no exact companion; a profile-specific contract is required.");
                designIndexEntries.Add(new(discovered.RootId, "NeedsContract", discovered.Code, message,
                    null, discovered.SourcePath, discovered.SourceSha256, discovered.DeclarationStart,
                    discovered.DeclarationLength, discovered.ModuleName, null, null, null, null,
                    RtlCode: "CWHLS2102", RtlMessage: "RTL was not attempted because this root needs a supported profile contract.",
                    Diagnostics: [new(discovered.Code, "Warning", message, discovered.SourcePath,
                        discovered.DeclarationStart, discovered.DeclarationLength)], SourceHwirMappings: []));
            }
            CSharpHlsRtlLocationMapV1 rtlLocationMap = BuildRtlLocationMap(parsed.SnapshotDigest!,
                request.Companion.Sha256, designIndexEntries);
            Dictionary<string, CSharpHlsRtlLocationRowV1> rtlLocationsByRoot =
                rtlLocationMap.Roots.ToDictionary(row => row.RootId, StringComparer.Ordinal);
            for (int i = 0; i < designIndexEntries.Count; i++)
                if (rtlLocationsByRoot.TryGetValue(designIndexEntries[i].RootId, out CSharpHlsRtlLocationRowV1? location))
                    designIndexEntries[i] = designIndexEntries[i] with { RtlMapping = location.Status };
            byte[] rtlLocationMapBytes = CSharpHlsRtlLocationMapCodecV1.Serialize(rtlLocationMap);
            designArtifacts.Add(new(CSharpHlsRtlLocationMapCodecV1.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, CSharpHlsRtlLocationMapCodecV1.FileName,
                rtlLocationMapBytes, Sha(rtlLocationMapBytes)));
            CSharpHlsDesignIndexV1 designIndex = new CSharpHlsDesignIndexV1(CSharpHlsDesignIndexCodecV1.Schema,
                parsed.SnapshotDigest!, request.Companion.Sha256, binding.BindingId,
                designIndexEntries.Select(entry => entry with
                { SourceHwirMappings = entry.SourceHwirMappings ?? [] }).ToArray());
            byte[] designIndexBytes = CSharpHlsDesignIndexCodecV1.Serialize(designIndex);
            string designIndexSha = Sha(designIndexBytes);
            byte[] sourceClassificationBytes = CreateSourceClassification(request, parsed, companionSet,
                rootSourceDependencies, discoveredIntents);
            string sourceClassificationSha = Sha(sourceClassificationBytes);
            designArtifacts.Add(new("csharp-hls-source-classification", StudioArtifactKind.CandidateRunProvenance,
                "csharp-hls-source-classification.json", sourceClassificationBytes, sourceClassificationSha));
            designArtifacts.Add(new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                "csharp-hls-design-index.json", designIndexBytes, designIndexSha));
            CompilationStageRecord[] stages = Enum.GetValues<CompilationStage>().Select(stage =>
                new CompilationStageRecord(stage, stage switch
                {
                    CompilationStage.BindingAuthorization or CompilationStage.SymbolResolution or
                    CompilationStage.SourceAdmission or CompilationStage.HardwareIrValidation => CompilationStageStatus.Completed,
                    CompilationStage.RtlEmission when anyRtlCandidate => CompilationStageStatus.Completed,
                    CompilationStage.RtlEmission when anyRtlRefusal => CompilationStageStatus.Refused,
                    _ => CompilationStageStatus.NotRun
                }, stage switch
                {
                    CompilationStage.BindingAuthorization => "Explicit request intent; candidate only.",
                    CompilationStage.SymbolResolution => "Exact Roslyn overload resolved from pinned source bytes.",
                    CompilationStage.SourceAdmission => "Bounded scalar frontend admitted source-owned body.",
                    CompilationStage.HardwareIrValidation => "Fail-closed HWIR validation completed.",
                    CompilationStage.RtlEmission => stageRtlMessage,
                    _ => "Not run by the C# HLS candidate producer."
                })).ToArray();
            IReadOnlyList<StudioSupplementArtifact> sourceSupplements =
                CreateSourceSupplements(request, parsed, result.SourceMaps);
            CSharpHlsDesignIndexEntryV1 selectedEvidenceRoot = designIndex.Roots.Single(
                root => root.RootId == binding.BindingId);
            StudioSupplementArtifact PinSupplement(IReadOnlyList<StudioSupplementArtifact> artifacts, string id) =>
                artifacts.Single(artifact => artifact.Id == id);
            string? evidenceRtlId = selectedEvidenceRoot.RtlArtifactId;
            string? evidenceRtlSha = selectedEvidenceRoot.RtlArtifactSha256;
            CSharpHlsPublicationArtifactPinV1? backendEmissionPin = null;
            if (selectedEvidenceRoot.RtlStatus == "CandidateOnly")
            {
                if (evidenceRtlId is null || evidenceRtlSha is null ||
                    !rootRtlAttempts.TryGetValue(binding.BindingId, out CSharpHlsRtlAttemptV1? selectedEmission) ||
                    selectedEmission.WorkspaceReceipt is not { } emissionReceipt ||
                    emissionReceipt.CandidateRtl.Files is not { Count: 1 } emittedRtl ||
                    emittedRtl[0].Sha256 != evidenceRtlSha ||
                    emissionReceipt.CanonicalHwirSha256 != selectedEvidenceRoot.ValidatorDigest ||
                    emissionReceipt.ModuleName != selectedEvidenceRoot.ModuleName)
                    throw new InvalidDataException("Candidate RTL is not bound to the selected root's rechecked workspace receipt.");
                CSharpHlsBackendEmissionEvidenceV1 emissionEvidence = new(
                    CSharpHlsBackendEmissionEvidenceCodecV1.Schema, "CandidateOnly", binding.BindingId,
                    CSharpHlsBackendEmissionEvidenceCodecV1.ContractVersion, emissionReceipt.ModuleName,
                    new(selectedEvidenceRoot.DesignArtifactId!, selectedEvidenceRoot.DesignArtifactSha256!),
                    emissionReceipt.ScalarAdmissionSha256, emissionReceipt.MlirSha256, "1.160.0",
                    emissionReceipt.CirctExecutableSha256, emissionReceipt.FileListPath,
                    emissionReceipt.FileListSha256, emissionReceipt.VersionAuditSha256,
                    emissionReceipt.ExportAuditSha256, emissionReceipt.CandidateRtl.LoweringDigest!,
                    new(evidenceRtlId, evidenceRtlSha));
                byte[] emissionBytes = CSharpHlsBackendEmissionEvidenceCodecV1.Serialize(emissionEvidence);
                string emissionSha = Sha(emissionBytes);
                designArtifacts.Add(new(CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId,
                    StudioArtifactKind.CandidateRunProvenance, CSharpHlsBackendEmissionEvidenceCodecV1.FileName,
                    emissionBytes, emissionSha));
                backendEmissionPin = new(CSharpHlsBackendEmissionEvidenceCodecV1.ArtifactId, emissionSha);
            }
            CSharpHlsPublicationEvidenceV3 publicationEvidence = new(
                CSharpHlsPublicationEvidenceCodecV3.Schema, "CandidateOnly", "NotRun",
                requestSha256, request.CaptureSha256, producerImageSha256, producerSourceSnapshotSha256,
                parsed.SnapshotDigest!, request.Companion.Sha256,
                new("csharp-hls-source-inventory", PinSupplement(sourceSupplements, "csharp-hls-source-inventory").Sha256),
                new("csharp-hls-captured-sources", PinSupplement(sourceSupplements, "csharp-hls-captured-sources").Sha256),
                new("csharp-hls-source-classification", PinSupplement(designArtifacts, "csharp-hls-source-classification").Sha256),
                binding.BindingId, selectedEvidenceRoot.CanonicalHwirSha256!,
                new(selectedEvidenceRoot.DesignArtifactId!, selectedEvidenceRoot.DesignArtifactSha256!),
                new("csharp-hls-design-index", designIndexSha),
                selectedEvidenceRoot.RtlStatus ?? "NotRun", selectedEvidenceRoot.RtlMapping ?? "Unmapped",
                evidenceRtlId is not null && evidenceRtlSha is not null
                    ? new(evidenceRtlId, evidenceRtlSha) : null,
                new(CSharpHlsRtlLocationMapCodecV1.ArtifactId, Sha(rtlLocationMapBytes)));
            byte[] publicationEvidenceBytes = CSharpHlsPublicationEvidenceCodecV3.Serialize(publicationEvidence);
            string publicationEvidenceSha = Sha(publicationEvidenceBytes);
            StudioSupplementArtifact publicationEvidenceArtifact = new(
                CSharpHlsPublicationEvidenceCodecV3.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
                CSharpHlsPublicationEvidenceCodecV3.FileName, publicationEvidenceBytes, publicationEvidenceSha);
            byte[] atomicReceiptBytes = CSharpHlsAtomicProducerReceiptCodecV5.Serialize(publicationEvidence, backendEmissionPin);
            string atomicReceiptSha = Sha(atomicReceiptBytes);
            StudioSupplementArtifact atomicReceiptArtifact = new(
                CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
                CSharpHlsAtomicProducerReceiptCodecV5.FileName, atomicReceiptBytes, atomicReceiptSha);
            StudioCompilerPublicationRequest publication = new StudioCompilerPublicationRequest("csharp-hls-" + intent.SemanticId,
                "C# HLS candidate " + intent.ModuleName, "csharp-hls-" + parsed.SnapshotDigest![..12],
                validated.Validated, new HwTargetDescription(request.Target.Name, request.Target.Family,
                    request.Target.Backend, ToolchainDigest: anyRtlCandidate
                        ? request.Toolchain.CirctExecutableSha256 : null), stages, Backend: rtlAttempt.Backend,
                Supplements: sourceSupplements.Concat(captureSupplements).Concat(designArtifacts).Concat(rtlSupplements)
                    .Append(publicationEvidenceArtifact).Append(atomicReceiptArtifact).ToArray(),
                SourceDigest: parsed.SnapshotDigest)
            {
                IncludeStructuralGraph = includeStudioGraph,
                StructuralGraphFormat = graphFormat ?? StudioVisualizationSchemas.Graph,
                StructuralGraphRootArtifactId = includeStudioGraph ? selectedEvidenceRoot.DesignArtifactId : null
            };
            string primaryDigest = primary.ArtifactSha("root-design");
            string? selectedRtlArtifactId = rootRtlAttempts.TryGetValue(binding.BindingId,
                out CSharpHlsRtlAttemptV1? selectedRtl) && selectedRtl.Status == "CandidateOnly"
                ? binding.BindingId == backendRootId ? "rtl-000" : RtlSupplementArtifactId(binding.BindingId)
                : null;
            object CreateReceiptPayload(string hwirPreviewSha, string sourceMapSha,
                string publishedDesignIndexSha, string publishedSourceClassificationSha,
                string? rtlArtifactSha, string manifestSha, string studioSnapshotSha) =>
                new { schema = "circuitweave.csharp-hls-receipt/v1", status = "CandidateOnly",
                    requestSha256, snapshotSha256 = parsed.SnapshotDigest,
                    captureSha256 = request.CaptureSha256,
                    companionSha256 = request.Companion.Sha256, profileId = request.ProfileId,
                    configuration = request.Configuration, targetFramework = request.Snapshot.TargetFramework,
                    producerVersion = typeof(CSharpHlsProduceCommand).Assembly.GetName().Version?.ToString() ?? "0.0.0.0",
                    producerImageSha256, producerSourceSnapshotSha256,
                    toolchain = new { sdkVersion = request.Toolchain.SdkVersion,
                        languageVersion = request.Toolchain.LanguageVersion, roslynVersion = request.Toolchain.RoslynVersion,
                        backendId = request.Toolchain.BackendId,
                        firtoolVersion = rtlAttempt.Status == "CandidateOnly" ? "1.160.0" : null,
                        firtoolSha256 = rtlAttempt.CirctExecutableSha256 },
                    root = new { id = binding.BindingId, selector = parsed.RootSelector,
                        symbolIdentitySha256 = binding.Source.SymbolDigest, sourcePath = binding.Source.Path,
                        sourceSha256 = binding.Source.SourceDigest, module = intent.ModuleName },
                    sourceIdentity = new { repository = request.SourceIdentity.Repository, commit = request.SourceIdentity.Commit },
                    // Full generated-source lineage remains in the canonical request and the published
                    // source inventory/captured-source artifacts. It is redundant in this bounded receipt.
                    generatorObservations = EnumerateGeneratorObservations(request.Snapshot).Select(row => new
                    {
                        projectId = row.ProjectId,
                        inputSnapshotSha256 = row.Observation.InputSnapshotSha256,
                        sandboxRequestSha256 = row.Observation.SandboxRequestSha256,
                        generatedSourceCount = row.Observation.GeneratedSourceCount,
                        evidence = row.Observation.Evidence, execution = row.Observation.Execution
                    }).ToArray(),
                    rootResolution,
                    designIndex = new { schema = CSharpHlsDesignIndexCodecV1.Schema,
                        artifactId = "csharp-hls-design-index", sha256 = publishedDesignIndexSha,
                        defaultRootId = designIndex.DefaultRootId,
                        roots = designIndex.Roots.Select(r => new { rootId = r.RootId, status = r.Status, code = r.Code,
                            designArtifactId = r.DesignArtifactId, designArtifactSha256 = r.DesignArtifactSha256,
                            canonicalHwirSha256 = r.CanonicalHwirSha256, validatorDigest = r.ValidatorDigest,
                            sourceHwirMappingStatus = r.SourceHwirMappingStatus,
                            sourceHwirMappingCount = r.SourceHwirMappings.Count,
                            sourceHwirMappingsOmitted = r.SourceHwirMappingsOmitted,
                            rtlStatus = r.RtlStatus, rtlMapping = r.RtlMapping, rtlCode = r.RtlCode,
                            rtlArtifactId = r.RtlArtifactId, rtlArtifactSha256 = r.RtlArtifactSha256,
                            diagnosticCount = r.Diagnostics.Count, diagnosticsTruncated = r.DiagnosticsTruncated }) },
                    sourceClassification = new { schema = CSharpHlsSourceClassificationCodecV1.Schema,
                        artifactId = "csharp-hls-source-classification", sha256 = publishedSourceClassificationSha,
                        fileCount = EnumerateCapturedSources(request.Snapshot).Count },
                    hwir = new { canonicalSha256 = primaryDigest,
                        validatorDigest = validated.Validated.CanonicalDigest, artifactId = "hwir", previewSha256 = hwirPreviewSha },
                    sourceMap = new { artifactId = "source-map", previewSha256 = sourceMapSha, disposition = "Partial" },
                    rtl = new { status = rtlAttempt.Status, code = rtlAttempt.Code, message = BoundMessage(rtlAttempt.Message),
                        isolatedCandidateStatus = rtlAttempt.IsolationCandidateStatus,
                        isolatedCandidateDirectory = rtlAttempt.IsolationCandidateDirectory,
                        isolatedTrust = rtlAttempt.IsolationTrust,
                        isolatedReceipt = rtlAttempt.IsolationReceipt,
                        mapping = designIndex.Roots.Single(r => r.RootId == binding.BindingId).RtlMapping,
                        artifactId = selectedRtlArtifactId,
                        sha256 = rtlArtifactSha,
                        scalarAdmissionSha256 = rtlAttempt.Status == "CandidateOnly"
                            ? rtlAttempt.WorkspaceReceipt?.ScalarAdmissionSha256 : null,
                        firtoolSha256 = rtlAttempt.CirctExecutableSha256, mlirSha256 = rtlAttempt.MlirSha256,
                        fileListSha256 = rtlAttempt.WorkspaceReceipt?.FileListSha256,
                        versionAuditSha256 = rtlAttempt.WorkspaceReceipt?.VersionAuditSha256,
                        exportAuditSha256 = rtlAttempt.WorkspaceReceipt?.ExportAuditSha256,
                        loweringDigest = rtlAttempt.Status == "CandidateOnly"
                            ? rtlAttempt.WorkspaceReceipt?.CandidateRtl.LoweringDigest : null },
                    verification = new { status = "NotRun", independentlyVerified = false },
                    manifestSha256 = manifestSha, studioSnapshotSha256 = studioSnapshotSha };
            string placeholderSha = new('0', 64);
            byte[] receiptBoundPreflight = SerializeBoundedReceipt(CreateReceiptPayload(
                placeholderSha, placeholderSha, designIndexSha, sourceClassificationSha,
                selectedRtlArtifactId is null ? null : placeholderSha, placeholderSha, placeholderSha));
            string PrepareResponse(CSharpHlsCompilationResult compiled)
            {
                StudioPublicationReceipt receipt = compiled.Publication;
                object receiptPayload = CreateReceiptPayload(compiled.ArtifactSha("hwir"), compiled.ArtifactSha("source-map"),
                    compiled.ArtifactSha("csharp-hls-design-index"), compiled.ArtifactSha("csharp-hls-source-classification"),
                    selectedRtlArtifactId is null ? null : compiled.ArtifactSha(selectedRtlArtifactId),
                    receipt.ManifestSha256, receipt.SnapshotDigest);
                byte[] receiptBytes = SerializeBoundedReceipt(receiptPayload);
                if (receiptBytes.Length != receiptBoundPreflight.Length)
                    throw new InvalidDataException("CWHLS2003: Producer receipt size changed after publication preflight.");
                using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes);
                if (unifiedResult)
                    return compiled.SerializeV1(request, producerImageSha256,
                        producerSourceSnapshotSha256, producerReceipt: receiptDocument.RootElement);
                return JsonSerializer.Serialize(new { status = "CandidateOnly", code = "CWHLS0000",
                snapshotDigest = compiled.SnapshotSha256, hwirSha256 = compiled.HwirSha256,
                publication = receipt.StableManifestPath, studioSnapshot = receipt.SnapshotDigest,
                publicationEvidence = compiled.ProvenancePointer(CSharpHlsPublicationEvidenceCodecV3.Schema,
                    CSharpHlsPublicationEvidenceCodecV3.ArtifactId),
                atomicReceipt = compiled.ProvenancePointer(CSharpHlsAtomicProducerReceiptCodecV5.Schema,
                    CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId),
                receipt = receiptDocument.RootElement,
                sourceMaps = result.SourceMaps, independentlyVerified = false,
                rtlEmitted = anyRtlCandidate || rtlAttempt.IsolationCandidateStatus == "CandidateOnly" });
            }
            return await CSharpHlsPublicationService.PublishAsync(publication, inputSpec.Workspace, requestSha256, request.Companion.Sha256,
                selectedEvidenceRoot.DesignArtifactId!, primaryDigest, new ScalarProfileResult(request.ProfileId), primary.Invocation, PrepareResponse, _token, _authorizePublicationClaim, _useStreamReceipt).ConfigureAwait(false);
        }
        catch (ToolBridgeRefusalException ex)
        {
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            {
                status = "Refused", code = ex.DiagnosticCode, message = ex.Message
            }), true);
        }
        catch (CirctScalarCandidateException ex)
        {
            _token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            {
                status = "Refused", code = ex.Code, message = ex.Message
            }), true);
        }
        catch (GeneratorAdmissionException ex)
        {
            _token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS1017", message = ex.Message, publication = "NotRun" }), true);
        }
        catch (RamWritebackScheduleRefusedException ex)
        {
            _token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            {
                status = "Refused", code = "CWHLS2003", message = ex.Message,
                reasonCode = ex.Outcome.ToString(), initiationInterval = ex.InitiationInterval,
                resourceMinimumII = ex.ResourceMinimumII, recurrenceMinimumII = ex.RecurrenceMinimumII,
                publication = "NotRun", verification = "NotRun"
            }), true);
        }
        catch (InvalidDataException ex) when (ex.Data["reasonCode"] is PersistentHardwareMemoryStages.IncompatibleCheckpoint)
        {
            _token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new
            {
                status = "Refused", code = "CWHLS2003", message = ex.Message,
                reasonCode = PersistentHardwareMemoryStages.IncompatibleCheckpoint
            }), true);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or HwCanonicalException or
            KeyNotFoundException or FormatException or OverflowException)
        {
            _token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.Refused, JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2003", message = ex.Message }), true);
        }
    }

    private sealed record CSharpHlsRtlAttemptV1(string Status, string Code, string Message,
        HardwareBackendResult? Backend = null, string? CirctExecutableSha256 = null,
        string? MlirSha256 = null, CirctCandidateWorkspace.Receipt? WorkspaceReceipt = null,
        string? IsolationCandidateStatus = null, string? IsolationCandidateDirectory = null,
        string? IsolationTrust = null, object? IsolationReceipt = null,
        IReadOnlyList<StudioSupplementArtifact>? AdditionalSupplements = null);

    private static string RtlSupplementArtifactId(string rootId) =>
        "csharp-hls-rtl-" + Sha(System.Text.Encoding.UTF8.GetBytes(rootId))[..32];

    private static CSharpHlsRtlAttemptV1 EmitSelectedRootRtl(HwValidatedDesign design,
        CSharpHlsToolchainV1 toolchain)
    {
        // A pinned executable identifies bytes; it does not isolate execution.
        // Keep the candidate emitter available to its library callers, but do
        // not let the production publisher launch native tools until an
        // approved isolation-aware ToolBridge is wired into this route.
        return new("NotRun", "CWHLS2105",
            "RTL was not run because no qualified isolation-aware native ToolBridge is available.");
    }

    private static string BoundMessage(string value) => value.Length <= CSharpHlsDesignIndexCodecV1.MaxDiagnosticMessageLength
        ? value : value[..(CSharpHlsDesignIndexCodecV1.MaxDiagnosticMessageLength - 1)] + "…";

    internal static CSharpHlsDesignDiagnosticV1[] BoundDiagnostics(IEnumerable<HwDiagnostic> diagnostics,
        out bool truncated)
    {
        truncated = false;
        List<HwDiagnostic> bounded = [];
        foreach (HwDiagnostic diagnostic in diagnostics)
        {
            if (bounded.Count == CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot)
            {
                truncated = true;
                break;
            }
            bounded.Add(diagnostic);
        }
        return bounded.Select(d => new CSharpHlsDesignDiagnosticV1(d.Code, d.Severity.ToString(),
                BoundMessage(d.Message), d.SourcePath, d.Start, d.Length))
            .OrderBy(d => d.SourcePath, StringComparer.Ordinal).ThenBy(d => d.Start)
            .ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray();
    }

    private static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

    internal static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    internal static CSharpHlsRtlLocationMapV1 BuildRtlLocationMap(string snapshotSha256,
        string companionSha256, IReadOnlyList<CSharpHlsDesignIndexEntryV1> roots)
    {
        List<CSharpHlsRtlLocationRowV1> rows = [];
        foreach (CSharpHlsDesignIndexEntryV1 root in roots.OrderBy(item => item.RootId, StringComparer.Ordinal))
        {
            string reason = root.RtlStatus == "CandidateOnly" && root.RtlArtifactId is not null &&
                root.RtlArtifactSha256 is not null
                ? "No independent source-to-RTL equivalence verifier established lineage; RTL location remains Unmapped even when structural locations are available."
                : "No candidate RTL artifact is available for independent source-to-HWIR-to-RTL verification.";
            rows.Add(new(root.RootId, "Unmapped", BoundMessage(reason),
                null, null, null, null, null, null, null, null, null, null, null,
                null, null, null, null, null, null));
        }
        return new(CSharpHlsRtlLocationMapCodecV1.Schema, snapshotSha256, companionSha256, rows);
    }

    internal static bool TryFindUniqueResultAssignment(string rtlText, out string moduleName,
        out int line, out int column)
    {
        moduleName = string.Empty;
        line = column = 0;
        string[] lines = rtlText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        List<(string Name, int Start, int End)> modules = [];
        int currentStart = -1;
        string? currentName = null;
        for (int i = 0; i < lines.Length; i++)
        {
            Match start = Regex.Match(lines[i], @"^\s*module\s+([A-Za-z_][A-Za-z0-9_$]*)\b");
            if (start.Success)
            {
                if (currentStart >= 0) return false;
                currentStart = i;
                currentName = start.Groups[1].Value;
            }
            if (currentStart >= 0 && Regex.IsMatch(lines[i], @"^\s*endmodule\b"))
            {
                modules.Add((currentName!, currentStart, i));
                currentStart = -1;
                currentName = null;
            }
        }
        if (currentStart >= 0 || modules.Count != 1) return false;
        (string name, int moduleStart, int moduleEnd) = modules[0];
        string body = string.Join("\n", lines[moduleStart..(moduleEnd + 1)]);
        if (!Regex.IsMatch(body, @"\boutput\b[^;)]*\bresult\b", RegexOptions.Singleline)) return false;
        List<(int Line, int Column)> assignments = [];
        for (int i = moduleStart; i <= moduleEnd; i++)
        {
            Match assignment = Regex.Match(lines[i], @"^(\s*)assign\s+result\s*=");
            if (assignment.Success) assignments.Add((i + 1, assignment.Groups[1].Length + 1));
        }
        if (assignments.Count != 1) return false;
        moduleName = name;
        line = assignments[0].Line;
        column = assignments[0].Column;
        return true;
    }

    private (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) BuildSourceHwirMappings(
        CSharpHlsRequestV2 request, HwValidatedDesign design, IEnumerable<HwSourceOrigin> sourceMaps,
        byte[] canonicalHwir, string canonicalHwirSha256, CSharpHlsSourceHwirRootIdentityV1 selectedRoot)
    {
        List<(string Kind, string Id, HwSourceOrigin? Origin)> elements = [];
        foreach (HwModule module in design.Design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            elements.Add(("module", module.Id, module.Origin));
            foreach (HwNode node in module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
                elements.Add(("node", module.Id + ":" + node.Id, node.Origin));
        }
        if (elements.Count > CSharpHlsDesignIndexCodecV1.MaxSourceHwirMappingsPerRoot)
            return ("Unmapped", [], elements.Count);

        Dictionary<string, CapturedSourceEntry> sources = EnumerateCapturedSources(request.Snapshot)
            .ToDictionary(s => s.Path, StringComparer.Ordinal);
        HashSet<HwSourceOrigin> frontendOrigins = sourceMaps.ToHashSet();
        Dictionary<string, (byte[] Bytes, string AssemblyName)> mappingSources = new(StringComparer.Ordinal);
        Dictionary<string, (string Text, SourceText PositionText)> sourceTexts = new(StringComparer.Ordinal);
        List<CSharpHlsSourceHwirMappingV1> rows = [];
        int omitted = 0;
        foreach ((string kind, string id, HwSourceOrigin? origin) in elements)
        {
            if (origin is null || !frontendOrigins.Contains(origin) ||
                !sources.TryGetValue(origin.Path, out CapturedSourceEntry? source) ||
                !string.Equals(origin.Assembly, source.AssemblyName, StringComparison.Ordinal) ||
                origin.IdentityDigest.Length != 64 || !origin.IdentityDigest.All(Uri.IsHexDigit) ||
                origin.Role is not (HwSourceRole.Primary or HwSourceRole.DependencyBody))
            {
                omitted++;
                continue;
            }
            if (origin.SpanStart is not int start || origin.SpanLength is not int length ||
                origin.Line is not int line || origin.Column is not int column ||
                start < 0 || length < 1 || line < 1 || column < 1)
                return ("Unmapped", [], elements.Count);

            if (!sourceTexts.TryGetValue(origin.Path, out (string Text, SourceText PositionText) capturedText))
            {
                byte[] bytes = Convert.FromBase64String(source.File.Base64);
                if (!source.File.Sha256.Equals(Sha(bytes), StringComparison.OrdinalIgnoreCase))
                    return ("Unmapped", [], elements.Count);
                mappingSources.Add(origin.Path, (bytes, source.AssemblyName));
                string decoded = PinnedRoslynCandidateInputs.DecodeUtf8Source(bytes);
                capturedText = (decoded, SourceText.From(decoded, Encoding.UTF8));
                sourceTexts.Add(origin.Path, capturedText);
            }
            string text = capturedText.Text;
            if (start > text.Length || length > text.Length - start)
            {
                return ("Unmapped", [], elements.Count);
            }
            if (!CSharpHlsSourcePositionV1.Matches(capturedText.PositionText, start, line, column))
                return ("Unmapped", [], elements.Count);
            string span = text.Substring(start, length);
            string spanSha = Sha(System.Text.Encoding.UTF8.GetBytes(span));
            rows.Add(new(origin.Path, source.File.Sha256, start, length, spanSha, line, column,
                origin.Type + "." + origin.Member, origin.IdentityDigest, origin.Role.ToString(),
                kind, id, canonicalHwirSha256));
        }
        CSharpHlsSourceHwirMappingV1[] frozen = rows.OrderBy(r => r.SourcePath, StringComparer.Ordinal)
            .ThenBy(r => r.SourceSpanStart).ThenBy(r => r.HwirElementKind, StringComparer.Ordinal)
            .ThenBy(r => r.HwirElementId, StringComparer.Ordinal).ToArray();
        return CSharpHlsSourceHwirMappingValidatorV1.Validate(frozen, omitted, canonicalHwir,
            canonicalHwirSha256, mappingSources, selectedRoot);
    }

    private IReadOnlyList<StudioSupplementArtifact> CreateSourceSupplements(
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed, IReadOnlyList<HwSourceOrigin> sourceMaps,
        PinnedRoslynMethodDeclarationV1[]? pinnedMethods = null)
    {
        IReadOnlyList<CapturedSourceEntry> capturedSources = EnumerateCapturedSources(request.Snapshot);
        Dictionary<string, CSharpHlsGeneratedSourceV1> generatedByPath =
            EnumerateGeneratedSources(request.Snapshot).ToDictionary(entry => entry.Path,
                entry => entry.Source, StringComparer.Ordinal);
        CapturedSourceEntry[] generatedSources = capturedSources.Where(source => generatedByPath.ContainsKey(source.Path)).ToArray();
        CapturedSourceEntry[] sdkGeneratedSources = capturedSources.Where(source => IsSdkGeneratedSource(source.Path)).ToArray();
        CapturedSourceEntry[] ordinarySources = capturedSources.Where(source =>
            !generatedByPath.ContainsKey(source.Path) && !IsSdkGeneratedSource(source.Path)).ToArray();
        byte[] projectGraphBytes = JsonSerializer.SerializeToUtf8Bytes(request.Snapshot.ProjectReferences ?? [],
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
        string projectGraphSha256 = Sha(projectGraphBytes);
        if (generatedSources.Length != generatedByPath.Count)
            throw new InvalidDataException("Generated-source inventory does not match the frozen project snapshot files.");
        using MemoryStream inventoryStream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(inventoryStream))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "circuitweave.source-coverage-index/v1");
            writer.WriteString("disposition", "incomplete-unqualified");
            writer.WriteString("project", request.SourceIdentity.Repository);
            writer.WriteString("configuration", request.Configuration);
            writer.WriteString("semanticReportSha256", parsed.SnapshotDigest);
            writer.WritePropertyName("captureVerification");
            JsonSerializer.Serialize(writer, new { schema = "circuitweave.source-capture-check/v1",
                status = "producer-reported-listed-inputs-match", semanticReportSha256 = parsed.SnapshotDigest,
                sourceCaptureSha256 = request.CaptureSha256, projectGraphSha256,
                checkedFiles = capturedSources.Count,
                rootProject = request.CaptureSha256 is not null && request.Snapshot.ProjectSha256 is not null
                    ? "matched" : "not-captured",
                scope = "Pinned request snapshot bytes, including every captured project graph node; this does not independently verify a working-tree checkout." });
            writer.WritePropertyName("capturedSourceFiles"); writer.WriteStartArray();
            foreach (CapturedSourceEntry sourceEntry in ordinarySources)
            {
                CSharpHlsSnapshotFileV1 source = sourceEntry.File;
                byte[] data = Convert.FromBase64String(source.Base64);
                if (data.Length > 2 * 1024 * 1024)
                    throw new InvalidDataException("Studio captured-source preview limit is 2 MiB per file.");
                writer.WriteStartObject(); writer.WriteString("path", sourceEntry.DisplayPath);
                writer.WriteString("relativePath", sourceEntry.Path.Replace('\\', '/'));
                writer.WriteString("sha256", source.Sha256); writer.WriteNumber("length", data.LongLength); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (sdkGeneratedSources.Length > 0)
            {
                writer.WritePropertyName("sdkGeneratedSourceFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in sdkGeneratedSources)
                {
                    byte[] data = Convert.FromBase64String(sourceEntry.File.Base64);
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("sha256", sourceEntry.File.Sha256); writer.WriteNumber("length", data.LongLength);
                    writer.WriteString("origin", "PinnedSdkTargets"); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (generatedSources.Length > 0)
            {
                writer.WritePropertyName("generatedSourceFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in generatedSources)
                {
                    CSharpHlsGeneratedSourceV1 generated = generatedByPath[sourceEntry.Path];
                    byte[] data = Convert.FromBase64String(sourceEntry.File.Base64);
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("sha256", sourceEntry.File.Sha256); writer.WriteNumber("length", data.LongLength);
                    writer.WriteString("generator", generated.GeneratorTypeIdentity); writer.WriteString("hintName", generated.HintName);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WritePropertyName("symbols"); writer.WriteStartArray();
            PinnedRoslynTypeDeclarationV1[] typeDeclarations = parsed.Inputs!
                .GetSourceTypeDeclarations().ToArray();
            PinnedRoslynMethodDeclarationV1[] methods = pinnedMethods ?? parsed.Inputs.GetSourceMethodDeclarations().ToArray();
            foreach (IGrouping<string, PinnedRoslynTypeDeclarationV1> type in typeDeclarations
                .GroupBy(d => d.AssemblyName + "\n" + d.Symbol, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                PinnedRoslynTypeDeclarationV1 firstType = type.First();
                writer.WriteStartObject(); writer.WriteString("symbol", firstType.Symbol);
                writer.WriteString("assembly", firstType.AssemblyName);
                writer.WriteString("kind", type.First().Kind);
                writer.WriteNumber("memberCount", methods.Count(m => m.AssemblyName == firstType.AssemblyName &&
                    m.ContainingType == firstType.Symbol));
                writer.WritePropertyName("coverage");
                JsonSerializer.Serialize(writer, new { inventory = "partial-semantic", hardwareRole = "unclassified",
                    hwir = "not-established", rtl = "not-established", simulation = "not-run",
                    independentVerification = "not-run", studio = "not-published" });
                writer.WritePropertyName("declarations"); writer.WriteStartArray();
                foreach (PinnedRoslynTypeDeclarationV1 declaration in type)
                {
                    writer.WriteStartObject(); writer.WritePropertyName("location"); writer.WriteStartObject();
                    writer.WriteString("file", SourceDisplayPath(request.Snapshot.SourceRoot, declaration.RelativePath));
                    writer.WriteNumber("startLine", declaration.StartLine);
                    writer.WriteNumber("startColumn", declaration.StartColumn);
                    writer.WriteEndObject(); writer.WritePropertyName("memberIds"); writer.WriteStartArray();
                    foreach (PinnedRoslynMethodDeclarationV1 method in methods.Where(m => m.AssemblyName == declaration.AssemblyName &&
                        m.ContainingType == declaration.Symbol && m.RelativePath == declaration.RelativePath))
                        writer.WriteStringValue(method.MemberId);
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WritePropertyName("members"); writer.WriteStartArray();
                foreach (PinnedRoslynMethodDeclarationV1 method in methods.Where(m => m.AssemblyName == firstType.AssemblyName &&
                    m.ContainingType == firstType.Symbol))
                {
                    writer.WriteStartObject(); writer.WriteString("id", method.MemberId); writer.WriteString("kind", method.Kind);
                    writer.WriteString("accessibility", method.Accessibility); writer.WriteBoolean("isStatic", method.IsStatic);
                    writer.WritePropertyName("locations"); writer.WriteStartArray();
                    string methodPath = SourceDisplayPath(request.Snapshot.SourceRoot, method.RelativePath);
                    List<(int Line, int Column)> locations = new List<(int Line, int Column)>();
                    int signatureStart = method.MemberId.IndexOf('(');
                    string methodPrefix = method.MemberId.StartsWith("M:", StringComparison.Ordinal)
                        ? method.MemberId[2..(signatureStart < 0 ? method.MemberId.Length : signatureStart)] : "";
                    foreach (HwSourceOrigin origin in sourceMaps.Where(o => o.Type + "." + o.Member == methodPrefix &&
                        o.Assembly == method.AssemblyName &&
                        o.SpanStart is int start && o.SpanLength is int length && length > 0 &&
                        start >= method.DeclarationSpan.Start && (long)start + length <= method.DeclarationSpan.End &&
                        string.Equals(o.Path.Replace('\\', '/'), method.RelativePath.Replace('\\', '/'), StringComparison.Ordinal) &&
                        o.Line is not null && o.Column is not null))
                        locations.Add((origin.Line!.Value, origin.Column!.Value));
                    if (locations.Count == 0) locations.Add((method.StartLine, method.StartColumn));
                    foreach ((int line, int column) in locations.Distinct().OrderBy(l => l.Line).ThenBy(l => l.Column))
                    {
                        writer.WriteStartObject(); writer.WriteString("file", methodPath);
                        writer.WriteNumber("startLine", line); writer.WriteNumber("startColumn", column);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject(); writer.Flush();
        }
        byte[] inventory = inventoryStream.ToArray();
        string inventorySha = Convert.ToHexString(SHA256.HashData(inventory)).ToLowerInvariant();
        using MemoryStream capturedStream = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(capturedStream))
        {
            writer.WriteStartObject(); writer.WriteString("schema", "circuitweave.captured-sources/v1");
            writer.WriteString("inventorySha256", inventorySha); writer.WritePropertyName("files"); writer.WriteStartArray();
            foreach (CapturedSourceEntry sourceEntry in ordinarySources)
            {
                writer.WriteStartObject(); writer.WriteString("path", sourceEntry.DisplayPath);
                CSharpHlsSnapshotFileV1 source = sourceEntry.File;
                writer.WriteString("bytes", source.Base64); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (sdkGeneratedSources.Length > 0)
            {
                writer.WritePropertyName("sdkGeneratedFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in sdkGeneratedSources)
                {
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("bytes", sourceEntry.File.Base64); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (generatedSources.Length > 0)
            {
                writer.WritePropertyName("generatedFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in generatedSources)
                {
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("bytes", sourceEntry.File.Base64); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject(); writer.Flush();
        }
        byte[] captured = capturedStream.ToArray();
        static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        return [new("csharp-hls-source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("csharp-hls-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", captured, Sha(captured))];
    }

    private string SourceDisplayPath(string root, string relative)
    {
        if (IsSdkGeneratedSource(relative)) return relative.Replace('\\', '/');
        const string projectMount = "/input/project";
        if (_sourceDisplayRoot is { } hostRoot &&
            (string.Equals(root.TrimEnd('/'), projectMount, StringComparison.Ordinal) ||
             root.StartsWith(projectMount + "/", StringComparison.Ordinal)))
        {
            string suffix = root.Length == projectMount.Length ? "" : root[projectMount.Length..].Trim('/');
            string mappedRoot = suffix.Length == 0 ? hostRoot : hostRoot.TrimEnd('\\', '/') + "\\" + suffix.Replace('/', '\\');
            return mappedRoot.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        }
        if (string.Equals(root.TrimEnd('/'), projectMount, StringComparison.Ordinal) ||
            root.StartsWith(projectMount + "/", StringComparison.Ordinal))
            throw new InvalidDataException("CWHLS2003: sandbox project source root has no capture-receipt-bound host display mapping.");
        if (root.Length >= 3 && char.IsAsciiLetter(root[0]) && root[1] == ':' && root[2] is '\\' or '/')
            return root.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        if (root.StartsWith("\\\\", StringComparison.Ordinal) || root.StartsWith("//", StringComparison.Ordinal))
            return root.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        return root.TrimEnd('/') + "/" + relative.Replace('\\', '/');
    }

    private static bool IsPortableAbsoluteRoot(string value)
    {
        bool drive = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/';
        bool unc = value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith("//", StringComparison.Ordinal);
        bool posix = value.StartsWith("/", StringComparison.Ordinal);
        return (drive || unc || posix) && value.Length <= 4096 && !value.Any(char.IsControl) &&
            !value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(part => part is "." or "..");
    }

    private byte[] CreateSourceClassification(CSharpHlsRequestV2 request,
        CSharpHlsRequestResultV2 parsed, CSharpHlsCompanionSetV1 companions,
        IReadOnlyDictionary<string, IReadOnlyList<string>> sourceDependencies,
        IReadOnlyList<CSharpHlsUncompanionedIntentV1> discoveredIntents)
    {
        CSharpHlsSourceClassificationFileV1[] files = EnumerateCapturedSources(request.Snapshot).Select(sourceEntry =>
        {
            string path = sourceEntry.Path.Replace('\\', '/');
            CSharpHlsSnapshotFileV1 source = sourceEntry.File;
            if (IsSdkGeneratedSource(path))
                return new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "UnreferencedSource", [],
                    "Pinned Microsoft.NET.Sdk generated Compile input; it has no editable project source location.");
            string[] rootIds = companions.Roots.Where(root =>
                    string.Equals(root.SourcePath.Replace('\\', '/'), path, StringComparison.Ordinal))
                .Select(root => root.RootId).Concat(discoveredIntents.Where(root =>
                    string.Equals(root.SourcePath, path, StringComparison.Ordinal)).Select(root => root.RootId))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string[] dependentRoots = sourceDependencies.Where(pair => pair.Value.Any(dependencyPath =>
                    string.Equals(dependencyPath.Replace('\\', '/'), path, StringComparison.Ordinal)))
                .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
            if (rootIds.Length > 0)
                return new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "HardwareRootSource",
                    rootIds.Concat(dependentRoots).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                    "Contains explicit companion roots or discovered hardware-intent methods; each root disposition and diagnostic is in csharp-hls-design-index/v2.");

            return dependentRoots.Length > 0
                ? new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "DependencyOnly", dependentRoots,
                    "Referenced in the source-owned method-call closure observed for the listed roots.")
                : new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "UnreferencedSource", [],
                    "Captured explicit compile input; no companion/discovered hardware-intent root or observed owned-body closure refers to this file.");
        }).ToArray();
        return CSharpHlsSourceClassificationCodecV1.Serialize(new(CSharpHlsSourceClassificationCodecV1.Schema,
            parsed.SnapshotDigest!, request.Companion.Sha256, files));
    }
}
