using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Contracts;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private const string ElasticSchema = "circuitweave.elastic-stage-result/v1";

    internal static string ElasticCapabilities() => JsonSerializer.Serialize(new
    {
        schema = "circuitweave.elastic-capabilities/v1", resultSchema = ElasticSchema,
        architecture = "fixed", schedule = "circuitweave.retained-schedule/v1",
        stopAfter = "rtl", clockedRtl = "CandidateOnly", flowControl = "GlobalStall",
        wrapperOption = "--elastic-module", outputStagesOption = "--elastic-stages",
        minimumOutputStages = 0, maximumOutputStages = 16,
        checkpointSchema = "circuitweave.fixed-pipeline-elastic/v1",
        maximumResponseBytes = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2,
        publication = "NotRun", verification = "NotRun"
    });

    internal static string PersistentElasticCapabilities() => JsonSerializer.Serialize(new
    {
        schema = "circuitweave.elastic-capabilities/v2", resultSchema = "circuitweave.elastic-stage-result/v2",
        architecture = "fixed", schedule = "circuitweave.retained-schedule/v1",
        stopAfter = "rtl", clockedRtl = "CandidateOnly", flowControl = "GlobalStall",
        wrapperOption = "--elastic-module", outputStagesOption = "--elastic-stages",
        minimumOutputStages = 0, maximumOutputStages = 16, stageStoreRequired = true,
        replayOption = "--resume-elastic", checkpointSchema = "circuitweave.elastic-checkpoint/v1",
        sidecarSchema = "circuitweave.fixed-pipeline-elastic/v1",
        coreFailureSchema = ScalarStageSchema, coreFailureOutcomes = new[] { "BackendFailed", "Refused" },
        publication = "NotRun", verification = "NotRun"
    });

    private static bool ValidElasticOptions(Dictionary<string, string> options, bool hasOwnedSchedule, out int stages)
    {
        string count = options["--elastic-stages"];
        string module = options["--elastic-module"];
        return int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out stages) &&
            stages is >= 0 and <= 16 && count == stages.ToString(CultureInfo.InvariantCulture) &&
            module is { Length: > 0 and <= 128 } && (char.IsAsciiLetter(module[0]) || module[0] == '_') &&
            module.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
            options.GetValueOrDefault("--architecture", "fixed") == "fixed" &&
            options.GetValueOrDefault("--stop-after") == "rtl" &&
            options.GetValueOrDefault("--clocked-rtl") == "CandidateOnly" &&
            options.ContainsKey("--schedule") != hasOwnedSchedule && options.ContainsKey("--schedule-sha256") &&
            !options.ContainsKey("--compare-forwarding") && !options.ContainsKey("--schedule-circt") &&
            !options.ContainsKey("--resume-schedule");
    }

    private static async Task<CSharpHlsCompileResponse> ElasticResultAsync(HardwareCompiler domain,
        CompilationResult<HardwareVariantResult> core, string module, int stages,
        string semanticId, string birId, string scheduleInputSha256, string producerImageSha256,
        string producerSourceSnapshotSha256, CompilerStageStore? store, string? replay, CancellationToken token,
        string? transferTracePath = null, string? transferTraceSha256 = null, bool includeCirctCore = false,
        string? coreReportPath = null, string? coreReportSha256 = null,
        IReadOnlyDictionary<string, string>? circtSvOptions = null, CSharpHlsToolchainV1? circtToolchain = null,
        string? circtWorkspace = null)
    {
        bool inspectTransfers = transferTracePath is not null || transferTraceSha256 is not null;
        if (inspectTransfers && (transferTracePath is null || transferTraceSha256 is null ||
            store is null || replay is null))
            throw new InvalidDataException("Pinned elastic transfer inspection requires a retained replay and both trace pins.");
        ElasticStageResult? retained = null;
        if (store is not null)
        {
            retained = replay is null
                ? await domain.RetainElasticAsync(core, module, stages, store, token).ConfigureAwait(false)
                : await domain.OpenElasticAsync(core, store, replay, token).ConfigureAwait(false);
            if (retained.Candidate.HandshakePlan is not { } expected ||
                expected.OutputStages != stages || expected.WrapperModule != module)
                throw new InvalidDataException("Elastic replay differs from the requested topology.");
        }
        ElasticPipelineCandidate wrapper = retained?.Candidate ?? await (stages == 0
            ? domain.LowerElasticAsync(core, module, token)
            : domain.LowerBufferedElasticAsync(core, module, stages, token)).ConfigureAwait(false);
        ElasticHandshakePlan plan = wrapper.HandshakePlan ?? throw new InvalidDataException("Missing elastic architecture.");
        byte[] checkpoint = plan.EncodeCheckpoint();
        if (inspectTransfers)
        {
            byte[] traceBytes = CpuWindowInspectCommand.ReadPinnedJson(transferTracePath!, transferTraceSha256!,
                16 * 1024 * 1024, token);
            ElasticTransferInputs inputs = ReadElasticTransferInputs(traceBytes);
            ElasticTransferReplayResult observed = retained!.ReplayRetainedTransfers(inputs, token);
            byte[] inspection = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "cw.elastic-transfer-inspection/v1", status = "CandidateOnly", stage = "ElasticTransferInspection",
                originalInvocation = inputs.Invocation, currentInvocation = core.Invocation,
                requestSha256 = core.RequestSha256, snapshotSha256 = core.SnapshotSha256,
                coreCheckpointSha256 = core.Profile.CheckpointSha256, coreHwirSha256 = core.HwirSha256,
                coreRtlSha256 = plan.RtlSha256, wrapperSha256 = plan.WrapperSha256,
                elasticCheckpointSha256 = retained.CheckpointSha256, plan.ArchitectureSha256,
                traceSha256 = transferTraceSha256, observed.Accepted, observed.Retired, observed.Dropped, observed.Edges,
                publication = "NotRun", verification = "NotRun", independentlyVerified = false
            }, JsonSerializerOptions.Web);
            if (inspection.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - 2)
                throw new InvalidDataException("Elastic transfer inspection report exceeds the response budget.");
            token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(inspection));
        }
        if (retained is not null)
        {
            // The retained address names the original envelope. The fresh invocation
            // has a new handshake sidecar even on byte-identical physical replay.
            byte[] result = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.elastic-stage-result/v2", status = "CandidateOnly", stage = "Elastic",
                core.Invocation, core.RequestSha256, core.SnapshotSha256, semanticId, birId,
                producerImageSha256, producerSourceSnapshotSha256, scheduleInputSha256,
                coreArchitectureId = core.Profile.ArchitectureId, coreCheckpointSha256 = core.Profile.CheckpointSha256,
                coreHwirSha256 = core.HwirSha256, coreRtlSha256 = plan.RtlSha256,
                retained.Stages, retained.CheckpointSha256, replayed = replay is not null,
                plan.ArchitectureSha256, plan.WrapperSha256, plan.BufferTopology, plan.OutputStages,
                plan.MaximumInflight, unstalledEdges = plan.LatencyEnabledEdges, flowControl = "GlobalStall",
                handshakeSha256 = Sha(checkpoint), handshakeBase64 = checkpoint,
                publication = "NotRun", verification = "NotRun", independentlyVerified = false
            }, JsonSerializerOptions.Web);
            if (result.Length > CSharpHlsProducerReceiptContractV1.MaximumBytes - 2)
                throw new InvalidDataException("Elastic stage report exceeds the response budget.");
            token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(result)) { ElasticResult = retained };
        }
        byte[] wrapperBytes = Encoding.UTF8.GetBytes(wrapper.WrapperSystemVerilog);
        byte[] coreBytes = core.Profile.Candidate!.CopyRtl()!;
        const int limit = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2;
        if ((long)checkpoint.Length + wrapperBytes.Length + coreBytes.Length > limit * 3 / 4)
            throw new InvalidDataException("Elastic artifacts exceed the inline response budget.");
        token.ThrowIfCancellationRequested();
        if (includeCirctCore)
        {
            var candidate = core.Profile.Candidate!;
            var design = candidate.OpenDesign();
            var validation = new FailClosedHardwareIrValidator().Validate(design.Design, token);
            if (!validation.Accepted || validation.Validated is not { FixedPipeline: not null } checkedDesign ||
                checkedDesign.CanonicalDigest != design.CanonicalDigest)
                throw new InvalidDataException("FG14-ELASTIC-CIRCT: Expected a validated fixed pipeline with explicit valid.");
            var backend = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
            HardwareMlirModule mlir = new CirctMlirLowerer().LowerToMlir(design, backend, token);
            byte[] hwir = candidate.CopyHwir();
            if (Sha(hwir) != core.HwirSha256 || Sha(coreBytes) != plan.RtlSha256 || Sha(wrapperBytes) != plan.WrapperSha256)
                throw new InvalidDataException("FG14-ELASTIC-CIRCT: Core or wrapper pins differ.");
            if ((long)hwir.Length + checkpoint.Length + wrapperBytes.Length + coreBytes.Length +
                Encoding.UTF8.GetByteCount(mlir.Text) > limit * 3 / 4)
                throw new InvalidDataException("Elastic CIRCT artifacts exceed the inline response budget.");

            using var buffer = new BoundedCaptureStream(limit, token);
            JsonSerializer.Serialize(buffer, new
            {
                schema = "circuitweave.elastic-core-circt-mlir/v1", status = "CandidateOnly",
                core.Invocation, core.RequestSha256, core.SnapshotSha256, semanticId, birId,
                producerImageSha256, producerSourceSnapshotSha256, scheduleInputSha256,
                coreArchitectureId = core.Profile.ArchitectureId, coreHwirSha256 = core.HwirSha256,
                hwirCanonicalDigest = design.CanonicalDigest, coreHwirBase64 = hwir,
                coreRtlSha256 = plan.RtlSha256, coreRtlBase64 = coreBytes,
                plan.ArchitectureSha256, plan.WrapperSha256, wrapperBase64 = wrapperBytes,
                plan.BufferTopology, plan.OutputStages, plan.MaximumInflight, unstalledEdges = plan.LatencyEnabledEdges,
                handshakeSha256 = Sha(checkpoint), handshakeBase64 = checkpoint,
                coreMlirText = mlir.Text, coreMlirSha256 = mlir.ContentDigest,
                coreCirctSv = "NotRun", rtlSimulation = "NotRun", publication = "NotRun"
            }, JsonSerializerOptions.Web);
            token.ThrowIfCancellationRequested();
            if (coreReportPath is not null)
            {
                var previous = CpuWindowInspectCommand.ReadPinnedJson(coreReportPath, coreReportSha256!, limit, token);
                var oldReport = JsonSerializer.Deserialize<JsonElement>(previous, ClockedParityCommand.Strict);
                var currentReport = JsonSerializer.Deserialize<JsonElement>(buffer.GetBuffer()
                    .AsSpan(0, checked((int)buffer.Length)), ClockedParityCommand.Strict);
                Guid originalInvocation = oldReport.GetProperty("invocation").GetGuid();
                byte[] originalHandshake = oldReport.GetProperty("handshakeBase64").GetBytesFromBase64();
                if (!plan.MatchesCheckpoint(originalInvocation, originalHandshake) ||
                    oldReport.GetProperty("handshakeSha256").GetString() != Sha(originalHandshake))
                    throw new InvalidDataException("FG14-ELASTIC-CIRCT: Original handshake checkpoint differs.");
                var normalized = JsonObject.Create(oldReport)!;
                normalized["invocation"] = core.Invocation;
                normalized["handshakeBase64"] = Convert.ToBase64String(checkpoint);
                normalized["handshakeSha256"] = Sha(checkpoint);
                if (!JsonNode.DeepEquals(normalized, JsonObject.Create(currentReport)))
                    throw new InvalidDataException("FG14-ELASTIC-CIRCT: Replayed core or wrapper differs from the pinned report.");
                if (circtSvOptions is not null)
                {
                    string sv = await ElasticCoreCirctSv.RunAsync(design, mlir, plan, originalInvocation,
                        coreReportSha256!, Sha(originalHandshake), scheduleInputSha256, circtToolchain!,
                        circtWorkspace!, circtSvOptions, token).ConfigureAwait(false);
                    if (circtSvOptions.ContainsKey("--elastic-core-prepare-pair"))
                        sv = ElasticCoreCirctPair.Build(plan, coreBytes, wrapperBytes, sv, coreReportSha256!,
                            circtSvOptions["--elastic-core-check-sv-sha256"], originalInvocation,
                            Sha(originalHandshake), token, circtSvOptions);
                    if (circtSvOptions.ContainsKey("--elastic-core-pair-plan"))
                        sv = ElasticCoreCirctCapture.Inspect(sv, circtSvOptions, token);
                    return new(CompilerOutcome.CandidateOnly, sv);
                }
                token.ThrowIfCancellationRequested();
                return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.elastic-core-circt-mlir-replay/v1", status = "CandidateOnly",
                    reportSha256 = coreReportSha256, originalInvocation, currentInvocation = core.Invocation,
                    core.RequestSha256, core.SnapshotSha256, scheduleInputSha256,
                    coreHwirSha256 = core.HwirSha256, coreRtlSha256 = plan.RtlSha256,
                    plan.WrapperSha256, coreMlirSha256 = mlir.ContentDigest,
                    replay = "Matched", coreCirctSv = "NotRun", rtlSimulation = "NotRun", publication = "NotRun"
                }, JsonSerializerOptions.Web));
            }
            return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
        }
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = ElasticSchema, status = core.Outcome.ToString(), stage = "Rtl",
            core.Invocation, core.RequestSha256, core.SnapshotSha256, semanticId, birId,
            producerImageSha256, producerSourceSnapshotSha256, scheduleInputSha256,
            coreArchitectureId = core.Profile.ArchitectureId, coreStages = core.Profile.Stages,
            coreCheckpointSha256 = core.Profile.CheckpointSha256, coreHwirSha256 = core.HwirSha256,
            plan.ArchitectureSha256, plan.BufferTopology, plan.OutputStages, plan.MaximumInflight,
            unstalledEdges = plan.LatencyEnabledEdges, flowControl = "GlobalStall",
            handshakeSha256 = Sha(checkpoint), handshakeBase64 = checkpoint,
            coreRtlSha256 = plan.RtlSha256, coreRtlBase64 = coreBytes,
            plan.WrapperSha256, wrapperBase64 = wrapperBytes,
            publication = "NotRun", verification = "NotRun", independentlyVerified = false
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        if (payload.Length > limit)
            throw new InvalidDataException("Elastic stage report exceeds the response budget.");
        token.ThrowIfCancellationRequested();
        return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(payload));
    }

    private static async Task<CSharpHlsCompileResponse> DualElasticResultAsync(HardwareCompiler domain,
        CompilationResult<HardwareVariantResult> core, string top, int stages,
        string semanticId, string birId, string scheduleInputSha256, string producerImageSha256,
        string producerSourceSnapshotSha256, CancellationToken token, IReadOnlyDictionary<string, string>? inspectionOptions)
    {
        string workerName = top + "_worker";
        var worker = await (stages == 0 ? domain.LowerElasticAsync(core, workerName, token) :
            domain.LowerBufferedElasticAsync(core, workerName, stages, token)).ConfigureAwait(false);
        var plan = worker.HandshakePlan ?? throw new InvalidDataException("Missing worker handshake plan.");
        var dual = DualElasticWorkers.Wrap(worker, top, token);
        byte[] coreRtl = core.Profile.Candidate!.CopyRtl()!;
        byte[] workerRtl = Encoding.UTF8.GetBytes(worker.WrapperSystemVerilog);
        byte[] topRtl = Encoding.UTF8.GetBytes(dual.SystemVerilog);
        byte[] sidecar = plan.EncodeCheckpoint();
        const int limit = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2;
        if ((long)coreRtl.Length + workerRtl.Length + topRtl.Length + sidecar.Length > limit * 3 / 4)
            throw new InvalidDataException("Dual elastic artifacts exceed the inline response budget.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.elastic-dual-stage-result/v1", status = "CandidateOnly",
            core.Invocation, core.RequestSha256, core.SnapshotSha256, semanticId, birId,
            producerImageSha256, producerSourceSnapshotSha256, scheduleInputSha256,
            coreHwirSha256 = core.HwirSha256, coreRtlSha256 = plan.RtlSha256,
            coreRtlBase64 = coreRtl, workerModule = plan.WrapperModule, workerSha256 = worker.WrapperSha256,
            workerBase64 = workerRtl, handshakeSha256 = Sha(sidecar), handshakeBase64 = sidecar,
            topModule = top, topSha256 = dual.Sha256, topBase64 = topRtl, ports = dual.Ports,
            workerCount = 2, workerOutputStages = stages,
            maximumInflight = checked(2 * plan.MaximumInflight + 1),
            arbitration = "RoundRobinRegisteredOutput", publication = "NotRun", verification = "NotRun"
        }, JsonSerializerOptions.Web);
        if (bytes.Length > limit)
            throw new InvalidDataException("Dual elastic stage report exceeds the response budget.");
        if (inspectionOptions is not null)
            return InspectDualElastic(bytes, plan, dual, inspectionOptions, token);
        token.ThrowIfCancellationRequested();
        return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(bytes));
    }

    private static ElasticTransferInputs ReadElasticTransferInputs(byte[] bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        RequireProperties(document.RootElement, "invocation", "wrapperSha256", "acceptedInputs", "expectedOutputs", "trace");
        JsonElement root = document.RootElement;
        RequireTupleArray(root.GetProperty("acceptedInputs"));
        RequireTupleArray(root.GetProperty("expectedOutputs"));
        JsonElement trace = root.GetProperty("trace");
        if (trace.ValueKind != JsonValueKind.Array || trace.GetArrayLength() is < 1 or > 65_536)
            throw new InvalidDataException("Elastic trace rows are outside the supported bound.");
        foreach (JsonElement row in trace.EnumerateArray())
        {
            RequireProperties(row, "reset", "inValid", "inReady", "input", "outValid", "outReady", "output");
            RequireNullableTuple(row.GetProperty("input"));
            RequireNullableTuple(row.GetProperty("output"));
        }
        return JsonSerializer.Deserialize<ElasticTransferInputs>(bytes,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
            ?? throw new InvalidDataException("Expected pinned elastic transfer inputs.");
    }

    private static void RequireTupleArray(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > 65_536)
            throw new InvalidDataException("Elastic expectation tuples are outside the supported bound.");
        foreach (JsonElement tuple in element.EnumerateArray()) RequireNullableTuple(tuple, allowNull: false);
    }

    private static void RequireNullableTuple(JsonElement element, bool allowNull = true)
    {
        if (allowNull && element.ValueKind == JsonValueKind.Null) return;
        RequireProperties(element, "fields");
        JsonElement fields = element.GetProperty("fields");
        if (fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() > 1024 ||
            fields.EnumerateArray().Any(field => field.ValueKind != JsonValueKind.String))
            throw new InvalidDataException("Elastic trace tuple fields have an invalid shape.");
    }

    private static void RequireProperties(JsonElement element, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Elastic trace object has an invalid shape.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!names.Add(property.Name)) throw new InvalidDataException("Elastic trace contains a duplicate property.");
        if (names.Count != expected.Length || expected.Any(name => !names.Contains(name)))
            throw new InvalidDataException("Elastic trace object has unexpected or missing properties.");
    }
}
