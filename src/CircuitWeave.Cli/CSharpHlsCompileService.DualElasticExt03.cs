using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private sealed record DualVectors(string Schema, string TraceSha256,
        ImmutableArray<ExternalSimulationVector> Vectors);

    private sealed record DualHost(string Schema, string PlanSha256, string ClockSha256, string RtlSha256,
        string VectorsSha256, string WorkingDirectory, string IverilogPath, string VvpPath,
        ExternalSimulationToolPin Iverilog, ExternalSimulationToolPin Vvp);

    private static readonly JsonSerializerOptions DualExt03Json = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 32
    };

    private static T DecodeDualExt03<T>(byte[] bytes, CancellationToken token)
    {
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 32 });
        int count = 0;
        while (reader.Read())
        {
            if ((++count & 4095) == 0) token.ThrowIfCancellationRequested();
            if (count > 2_000_000) throw new InvalidDataException("Dual EXT03 JSON exceeds the token budget.");
        }
        return JsonSerializer.Deserialize<T>(bytes, DualExt03Json) ??
            throw new InvalidDataException("Missing dual EXT03 document.");
    }

    private static CSharpHlsCompileResponse InspectDualElasticExt03(ElasticHandshakePlan plan,
        DualElasticCandidate dual, byte[] originalExport, Guid invocation, ImmutableArray<DualElasticEdge> edges,
        ImmutableArray<DualElasticPostEdge> postEdges, IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("FG-08/09-EXT03: " + reason);
        }
        token.ThrowIfCancellationRequested();
        Require(invocation != Guid.Empty && !edges.IsDefault && edges.Length is >= 5 and <= 4096 &&
            !postEdges.IsDefault && postEdges.Length == edges.Length &&
            edges[0] is { Reset: true }, "Expected a bounded reset-first trace.");

        Require(Sha(originalExport) == options["--dual-elastic-export-sha256"], "Original export pin differs.");
        JsonElement export = DecodeDualExt03<JsonElement>(originalExport, token);
        Require(export.GetProperty("invocation").GetGuid() == invocation, "Original invocation differs.");
        string top = export.GetProperty("topModule").GetString() ?? "";
        Require(top != "cw_ext03_tb" && plan.CoreModule != "cw_ext03_tb" && plan.WrapperModule != "cw_ext03_tb" &&
            !dual.Ports.Any(p => p.Name == "dut"), "Top or port collides with the EXT03 harness.");
        byte[] core = export.GetProperty("coreRtlBase64").GetBytesFromBase64();
        byte[] worker = export.GetProperty("workerBase64").GetBytesFromBase64();
        byte[] topBytes = export.GetProperty("topBase64").GetBytesFromBase64();
        Require(core.Length > 0 && worker.Length > 0 && topBytes.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(dual.SystemVerilog)) &&
            Sha(core) == plan.RtlSha256 && Sha(worker) == plan.WrapperSha256 && Sha(topBytes) == dual.Sha256 &&
            export.GetProperty("coreRtlSha256").GetString() == plan.RtlSha256 &&
            export.GetProperty("workerSha256").GetString() == plan.WrapperSha256 &&
            export.GetProperty("topSha256").GetString() == dual.Sha256,
            "Exported RTL differs from the issued worker and top.");
        Require((long)core.Length + worker.Length + topBytes.Length + 2 <= 8 * 1024 * 1024,
            "Combined RTL exceeds the EXT03 file budget.");
        using var joined = new MemoryStream();
        joined.Write(core); joined.WriteByte(10); joined.Write(worker); joined.WriteByte(10); joined.Write(topBytes);
        return CheckDualExt03Samples(plan, dual, top, joined.ToArray(), invocation, edges, postEdges, options, token);
    }

    private static CSharpHlsCompileResponse CheckDualExt03Samples(ElasticHandshakePlan plan,
        DualElasticCandidate dual, string top, byte[] rtl, Guid invocation, ImmutableArray<DualElasticEdge> edges,
        ImmutableArray<DualElasticPostEdge> postEdges, IReadOnlyDictionary<string, string> options, CancellationToken token,
        DualElasticReplayResult? replaySummary = null, string? coverageMode = null)
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("FG-08/09-EXT03: " + reason);
        }
        byte[] Read(string key, int limit) =>
            CpuWindowInspectCommand.ReadPinnedJson(options[key], options[key + "-sha256"], limit, token);
        string rtlPin = Sha(rtl);

        byte[] vectorBytes = Read("--dual-elastic-vectors", 8 * 1024 * 1024);
        string vectorsPin = options["--dual-elastic-vectors-sha256"];
        var vectors = DecodeDualExt03<DualVectors>(vectorBytes, token);
        Require(vectors.Schema == "cw.dual-elastic-vectors/v1" &&
            vectors.TraceSha256 == options["--dual-elastic-trace-sha256"] &&
            !vectors.Vectors.IsDefault && vectors.Vectors.Length == 2 * edges.Length - 1,
            "Vector trace identity or sample count differs.");

        var clock = plan.Ports.Single(p => p.Kind == HwSignalKind.Clock).Name;
        var reset = plan.Ports.Single(p => p.Kind == HwSignalKind.Reset).Name;
        var inputPorts = plan.Ports.Where(p => p.Direction == HwPortDirection.Input &&
            p.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset) &&
            p.Name is not (HwClockedProfiles.ValidInput or "out_ready")).ToArray();
        var outputPorts = plan.Ports.Where(p => p.Direction == HwPortDirection.Output &&
            p.Name is not (HwClockedProfiles.ValidOutput or "in_ready")).ToArray();
        static string Hex(string bits, int width)
        {
            if (bits is null || bits.Length != width || width is < 1 or > 64 || bits.Any(c => c is not ('0' or '1')))
                throw new InvalidDataException("Invalid dual elastic tuple bits.");
            return Convert.ToUInt64(bits, 2).ToString("x" + ((width + 3) / 4).ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
        }
        static string Bit(bool value) => value ? "1" : "0";
        static void Equal(IReadOnlyDictionary<string, string> map, string name, string expected,
            int edge, string phase)
        {
            if (map is null || !map.TryGetValue(name, out string? actual) || actual != expected)
                throw new InvalidDataException($"FG-08/09-EXT03: {phase} vector at edge {edge} differs at port {name}.");
        }
        // The physical tag and payload registers remain visible even when valid
        // is masked. Only a grant overwrites them, and synchronous reset clears
        // them at the rising edge, never at the preceding low sample.
        string heldTag = "0";
        string[] heldData = outputPorts.Select(p => new string('0', (p.Type.Width + 3) / 4)).ToArray();
        void CheckSlot(IReadOnlyDictionary<string, string> outputs, int edge, string phase)
        {
            Equal(outputs, "out_worker", heldTag, edge, phase);
            for (int p = 0; p < outputPorts.Length; p++)
                Equal(outputs, outputPorts[p].Name, heldData[p], edge, phase);
        }
        for (int i = 0; i < edges.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var edge = edges[i];
            Require(edge is { Workers.Length: 2 }, "Missing worker edge.");
            var low = vectors.Vectors[i == 0 ? 0 : 2 * i - 1];
            var high = vectors.Vectors[2 * i];
            string lowPhase = i == 0 ? "Reset warmup" : "Pre-edge";
            Require(low is not null, $"Missing {lowPhase} vector at edge {i}.");
            Require(high is not null, $"Missing post-edge vector at edge {i}.");
            Equal(low!.Inputs, clock, i == 0 ? "1" : "0", i, lowPhase);
            Equal(low.Inputs, reset, Bit(edge.Reset), i, lowPhase);
            Equal(low.Inputs, "out_ready", Bit(edge.OutReady), i, lowPhase);
            Equal(low.ExpectedOutputs, "out_valid", Bit(edge.OutValid), i, lowPhase);
            if (edge.OutValid)
            {
                Require(edge.OutWorker is 0 or 1 && edge.Output is not null &&
                    !edge.Output.Fields.IsDefault && edge.Output.Fields.Length == outputPorts.Length,
                    "Invalid output tuple.");
                Equal(low.ExpectedOutputs, "out_worker", edge.OutWorker == 1 ? "1" : "0", i, lowPhase);
                for (int p = 0; p < outputPorts.Length; p++)
                    Equal(low.ExpectedOutputs, outputPorts[p].Name, Hex(edge.Output!.Fields[p], outputPorts[p].Type.Width), i, lowPhase);
            }
            CheckSlot(low.ExpectedOutputs, i, lowPhase);
            var post = postEdges[i];
            Require(post is not null, "Missing post-edge expectation.");
            Equal(high!.ExpectedOutputs, "out_valid", Bit(post.OutValid), i, "Post-edge");
            if (post.OutValid)
            {
                Require(post.OutWorker is 0 or 1 && post.Output is not null &&
                    !post.Output.Fields.IsDefault && post.Output.Fields.Length == outputPorts.Length,
                    "Invalid post-edge output tuple.");
                heldTag = post.OutWorker == 1 ? "1" : "0";
                for (int p = 0; p < outputPorts.Length; p++)
                    heldData[p] = Hex(post.Output!.Fields[p], outputPorts[p].Type.Width);
            }
            else
            {
                Require(post.OutWorker is null && post.Output is null, "Invalid payload on a post-edge invalid output.");
                if (edge.Reset)
                {
                    heldTag = "0";
                    for (int p = 0; p < outputPorts.Length; p++)
                        heldData[p] = new string('0', (outputPorts[p].Type.Width + 3) / 4);
                }
            }
            CheckSlot(high.ExpectedOutputs, i, "Post-edge");
            Equal(high.ExpectedOutputs, "w0_in_ready", Bit(post.Worker0InReady), i, "Post-edge");
            Equal(high.ExpectedOutputs, "w1_in_ready", Bit(post.Worker1InReady), i, "Post-edge");
            for (int w = 0; w < 2; w++)
            {
                var sample = edge.Workers[w];
                Require(sample is not null, "Missing worker sample.");
                Equal(low.Inputs, $"w{w}_" + HwClockedProfiles.ValidInput, Bit(sample!.InValid), i, lowPhase);
                Equal(low.ExpectedOutputs, $"w{w}_in_ready", Bit(sample.InReady), i, lowPhase);
                if (sample.InValid && (!edge.Reset || sample.Input is not null))
                {
                    Require(sample.Input is not null && !sample.Input.Fields.IsDefault &&
                        sample.Input.Fields.Length == inputPorts.Length, "Invalid input tuple.");
                    for (int p = 0; p < inputPorts.Length; p++)
                        Equal(low.Inputs, $"w{w}_" + inputPorts[p].Name,
                            Hex(sample.Input!.Fields[p], inputPorts[p].Type.Width), i, lowPhase);
                }
            }
        }

        var scenario = new ExternalSimulationScenario(dual.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
            p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray(),
            vectors.Vectors, true, ExternalSimulationDigests.ClockedPairContractText(new(clock, reset) { PreEdgeHandshake = true }))
        { ClockedPair = new(clock, reset) { PreEdgeHandshake = true } };
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(top, scenario);
        RequireDualExt03Boundary(scenario, token);
        string canonicalPlan = ExternalSimulationDigests.Plan(scenario);
        string planPin = ExternalSimulationDigests.Text(canonicalPlan);
        string clockPin = ExternalSimulationDigests.ClockSha256(scenario);
        Require(Encoding.UTF8.GetByteCount(canonicalPlan) <= 32 * 1024 * 1024, "Canonical plan exceeds EXT03 budget.");

        bool hasHost = options.ContainsKey("--dual-elastic-host");
        bool hasCapture = options.ContainsKey("--dual-elastic-capture");
        Require(hasHost == hasCapture && (replaySummary is null || hasCapture),
            "Host profile and capture are required together and for a replay summary.");
        if (!hasHost)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "cw.dual-elastic-ext03-plan/v1", status = "CandidateOnly", invocation,
                exportSha256 = options["--dual-elastic-export-sha256"], traceSha256 = vectors.TraceSha256,
                expectationsSha256 = options["--dual-elastic-expectations-sha256"],
                vectorsSha256 = vectorsPin, rtlSha256 = rtlPin, rtlBase64 = rtl, topModule = top,
                planSha256 = planPin, clockSha256 = clockPin, harnessSha256 = artifacts.HarnessSha256,
                driverSha256 = artifacts.DriverSha256, clockContractText = scenario.ClockContractText,
                clockedPair = scenario.ClockedPair, ports = scenario.Ports, vectorCount = scenario.Vectors.Count,
                risingEdges = edges.Length, preEdgeSamples = edges.Length - 1, resetWarmupSamples = 1,
                publication = "NotRun", qualification = "NotRun"
            }, DualExt03Json);
            Require(bytes.Length <= CSharpHlsProducerReceiptContractV1.MaximumBytes - 2, "Plan response exceeds producer budget.");
            token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(bytes));
        }

        var host = DecodeDualExt03<DualHost>(Read("--dual-elastic-host", 16 * 1024), token);
        var request = BindDualExt03Host(host, top, scenario, rtlPin, vectorsPin);
        var observation = DecodeDualExt03<ExternalSimulationObservation>(Read("--dual-elastic-capture", 32 * 1024 * 1024), token);
        int matched = ClockedParityObservation.ReplaySingle(request, observation, host.IverilogPath, host.VvpPath);
        Require(matched == edges.Length, "Replayed edge count differs.");
        token.ThrowIfCancellationRequested();
        var report = new
        {
            schema = replaySummary is null ? "cw.dual-elastic-ext03-inspection/v1" : "cw.dual-elastic-ext03-inspection/v2",
            status = "CandidateOnly", invocation,
            exportSha256 = options["--dual-elastic-export-sha256"], traceSha256 = vectors.TraceSha256,
            expectationsSha256 = options["--dual-elastic-expectations-sha256"],
            vectorsSha256 = vectorsPin, hostSha256 = options["--dual-elastic-host-sha256"],
            captureSha256 = options["--dual-elastic-capture-sha256"], rtlSha256 = rtlPin, planSha256 = planPin,
            clockSha256 = clockPin, clockContractText = scenario.ClockContractText, ports = scenario.Ports,
            observation.ToolInvocationSha256, matchedEdges = matched,
            matchedSamples = vectors.Vectors.Length, preEdgeSamples = edges.Length - 1, resetWarmupSamples = 1,
            publication = "NotRun", qualification = "NotRun",
            independentlyVerified = false
        };
        if (replaySummary is null)
            return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(report, DualExt03Json));
        Require(replaySummary.Edges == matched, "Replay summary and capture edge counts differ.");
        var detailed = JsonSerializer.SerializeToNode(report, DualExt03Json)!.AsObject();
        detailed["replaySummary"] = JsonSerializer.SerializeToNode(new
        {
            workers = Enumerable.Range(0, 2).Select(worker => new
            {
                worker, accepted = replaySummary.Accepted[worker], retired = replaySummary.Retired[worker],
                dropped = replaySummary.Dropped[worker], contendedGrants = replaySummary.ContendedGrantsByWorker[worker],
                sharedSlotReplacements = replaySummary.SharedSlotReplacementsByWorker[worker]
            }),
            replaySummary.ContendedGrants, replaySummary.ConsecutiveContendedAlternations,
            replaySummary.SharedStallEdges, replaySummary.ResetEdges,
            coverageMode, coverage = coverageMode is null ? "NotRun" : "Matched"
        }, DualExt03Json);
        return new(CompilerOutcome.CandidateOnly, detailed.ToJsonString(DualExt03Json));
    }

    private static ExternalSimulationRequest BindDualExt03Host(DualHost host, string top,
        ExternalSimulationScenario scenario, string rtlPin, string vectorsPin)
    {
        static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("FG-08/09-EXT03: " + reason);
        }

        string planPin = ExternalSimulationDigests.PlanSha256(scenario);
        string clockPin = ExternalSimulationDigests.ClockSha256(scenario);
        static bool Tool(ExternalSimulationToolPin? p, string id) => p is not null && p.ToolId == id &&
            ExternalSimulationDigests.IsSha256(p.BinarySha256) &&
            ExternalSimulationDigests.IsSha256(p.VersionTranscriptSha256) &&
            p.ExactVersion is { Length: >= 4 and <= 128 } && !p.ExactVersion.Any(char.IsControl);
        Require(host.Schema == "cw.dual-elastic-ext03-host/v1" && host.PlanSha256 == planPin &&
            host.ClockSha256 == clockPin && host.RtlSha256 == rtlPin && host.VectorsSha256 == vectorsPin &&
            ClockedParityObservation.CanonicalLinuxPath(host.WorkingDirectory) && host.WorkingDirectory != "/" &&
            ClockedParityObservation.CanonicalLinuxPath(host.IverilogPath) && host.IverilogPath != "/" &&
            ClockedParityObservation.CanonicalLinuxPath(host.VvpPath) && host.VvpPath != "/" &&
            host.IverilogPath != host.VvpPath && Tool(host.Iverilog, "iverilog") && Tool(host.Vvp, "vvp"),
            "Host approval differs from the reconstructed plan.");
        return new ExternalSimulationRequest(rtlPin, planPin, top, clockPin, [])
        {
            SourcePath = host.WorkingDirectory + "/vectors.json", SourceSha256 = vectorsPin,
            RtlPath = host.WorkingDirectory + "/candidate.sv", WorkingDirectory = host.WorkingDirectory,
            Scenario = scenario, Iverilog = host.Iverilog, Vvp = host.Vvp
        };
    }
}
