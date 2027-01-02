using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Contracts;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private sealed record DualExpectations(string Schema, Guid Invocation, string ExportSha256,
        string TopSha256, ImmutableArray<DualElasticWorkerExpectations> Workers);
    private sealed record DualTrace(string Schema, Guid Invocation, string ExportSha256, string TopSha256,
        string ExpectationsSha256, ImmutableArray<DualElasticEdge> Edges);

    private static readonly JsonSerializerOptions DualReplayOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 32,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    private static (byte[] Bytes, JsonElement Export, Guid Invocation) OpenDualElasticExport(byte[] current,
        ElasticHandshakePlan plan, IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        byte[] originalBytes = CpuWindowInspectCommand.ReadPinnedJson(options["--dual-elastic-export"],
            options["--dual-elastic-export-sha256"], CSharpHlsProducerReceiptContractV1.MaximumBytes - 2, token);

        // All of the original fields must match a fresh emission. Only the
        // invocation and its embedded sidecar can vary across the two runs.
        var original = JsonSerializer.Deserialize<JsonElement>(originalBytes, DualReplayOptions);
        var fresh = JsonSerializer.Deserialize<JsonElement>(current, DualReplayOptions);
        RequireProperties(original, fresh.EnumerateObject().Select(p => p.Name).ToArray());
        Guid invocation = original.GetProperty("invocation").GetGuid();
        byte[] sidecar = original.GetProperty("handshakeBase64").GetBytesFromBase64();
        if (invocation == Guid.Empty || !plan.MatchesCheckpoint(invocation, sidecar) ||
            Sha(sidecar) != original.GetProperty("handshakeSha256").GetString())
            throw new InvalidDataException("Dual elastic export has a mismatched original invocation or sidecar.");
        var comparison = JsonNode.Parse(current)!.AsObject();
        comparison["invocation"] = invocation.ToString("D");
        comparison["handshakeSha256"] = Sha(sidecar);
        comparison["handshakeBase64"] = Convert.ToBase64String(sidecar);
        if (!JsonNode.DeepEquals(comparison, JsonNode.Parse(originalBytes)))
            throw new InvalidDataException("Dual elastic export differs from the fresh pinned emission.");
        return (originalBytes, original, invocation);
    }

    private const string DualRoundRobinCoverage = "round-robin-v2";
    private const string DualJointResetCoverage = "joint-reset-v3";
    private const string DualSharedSlotCoverage = "shared-slot-v4";
    private const string DualCoverageModes = "true, round-robin-v2, joint-reset-v3 or shared-slot-v4";

    private static bool IsDualCoverageMode(string? mode) =>
        mode is "true" or DualRoundRobinCoverage or DualJointResetCoverage or DualSharedSlotCoverage;

    private static void RequireDualCoverage(DualElasticReplayResult replay, ImmutableArray<DualElasticEdge> edges,
        string mode, CancellationToken token)
    {
        if (replay.ContendedGrants == 0)
            throw new InvalidDataException("FG-08/09-COVERAGE: No contended grant.");
        if ((mode is DualRoundRobinCoverage or DualJointResetCoverage or DualSharedSlotCoverage) &&
            (replay.ContendedGrantsByWorker is not [> 0, > 0] || replay.ConsecutiveContendedAlternations == 0))
            throw new InvalidDataException("FG-08/09-COVERAGE: Expected alternating consecutive contended grants to both workers.");
        int[] pending = [0, 0];
        bool[] isolated = [false, false], held = [false, false], flushed = [false, false], recovered = [false, false];
        bool previousSharedStall = false, jointReset = false, jointRecovery = false;
        bool[] retiredInInterval = [false, false];
        foreach (var edge in edges)
        {
            token.ThrowIfCancellationRequested();
            if (edge.Reset)
            {
                // Both queues must be occupied on the same reset. Each reset
                // starts a new interval, so two partial recoveries cannot combine.
                jointReset = previousSharedStall && pending[0] > 0 && pending[1] > 0;
                for (int w = 0; w < 2; w++)
                {
                    flushed[w] |= pending[w] > 0;
                    pending[w] = 0;
                    retiredInInterval[w] = false;
                }
                previousSharedStall = false;
                continue;
            }
            previousSharedStall = edge.OutValid && !edge.OutReady;
            for (int w = 0; w < 2; w++)
            {
                var worker = edge.Workers[w];
                isolated[w] |= worker.InValid && !worker.InReady &&
                    edge.Workers[1 - w] is { InValid: true, InReady: true };
                if (worker.InValid && worker.InReady) pending[w]++;
            }
            if (edge.OutWorker is not int tag) continue;
            if (!edge.OutReady)
            {
                held[tag] = true;
                continue;
            }
            pending[tag]--;
            recovered[tag] |= flushed[tag];
            retiredInInterval[tag] = true;
            jointRecovery |= jointReset && retiredInInterval[0] && retiredInInterval[1];
        }
        for (int w = 0; w < 2; w++)
            if (!isolated[w] || !held[w] || !recovered[w])
                throw new InvalidDataException($"FG-08/09-COVERAGE: Worker {w} isolatedStall={isolated[w]}, outputHeld={held[w]}, resetDrop={flushed[w]}, retiredAfterDrop={recovered[w]}.");
        if ((mode is DualJointResetCoverage or DualSharedSlotCoverage) && !jointRecovery)
            throw new InvalidDataException("FG-08/09-COVERAGE: Expected shared output stall immediately before reset with both workers pending and retirement of both after that reset.");
        if (mode == DualSharedSlotCoverage && replay.SharedSlotReplacementsByWorker is not [> 0, > 0])
            throw new InvalidDataException("FG-08/09-COVERAGE: Expected same-edge retirement and replacement of the shared slot in both worker directions.");
    }

    private static CSharpHlsCompileResponse InspectDualElastic(byte[] current, ElasticHandshakePlan plan,
        DualElasticCandidate dual, IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        const int observationLimit = 16 * 1024 * 1024;
        byte[] Read(string key, int limit) =>
            CpuWindowInspectCommand.ReadPinnedJson(options[key], options[key + "-sha256"], limit, token);
        string exportPin = options["--dual-elastic-export-sha256"];
        var (originalBytes, original, invocation) = OpenDualElasticExport(current, plan, options, token);
        if (options.ContainsKey("--dual-elastic-lineage"))
            return new(CompilerOutcome.CandidateOnly, DualElasticLineage.Build(original, dual, exportPin, token));
        if (options.TryGetValue("--dual-elastic-check-lineage", out string? lineagePath))
            DualElasticLineage.Require(original, dual, exportPin, lineagePath, options["--dual-elastic-check-lineage-sha256"], token);

        string expectationsPin = options["--dual-elastic-expectations-sha256"];
        string tracePin = options["--dual-elastic-trace-sha256"];
        byte[] expectationsBytes = Read("--dual-elastic-expectations", observationLimit);
        byte[] traceBytes = Read("--dual-elastic-trace", observationLimit);
        var expected = JsonSerializer.Deserialize<DualExpectations>(expectationsBytes, DualReplayOptions) ??
            throw new InvalidDataException("Missing dual elastic expectations.");
        var observed = JsonSerializer.Deserialize<DualTrace>(traceBytes, DualReplayOptions) ??
            throw new InvalidDataException("Missing dual elastic trace.");
        if (expected.Schema != "cw.dual-elastic-expectations/v1" ||
            observed.Schema != "cw.dual-elastic-trace/v1" ||
            expected.Invocation != invocation || observed.Invocation != invocation ||
            expected.ExportSha256 != exportPin || observed.ExportSha256 != exportPin ||
            expected.TopSha256 != dual.Sha256 || observed.TopSha256 != dual.Sha256 ||
            observed.ExpectationsSha256 != expectationsPin)
            throw new InvalidDataException("Dual elastic observations differ from the independently pinned export or expectations.");

        void RequireCoverage(DualElasticReplayResult replay)
        {
            if (options.TryGetValue("--dual-elastic-require-coverage", out var mode))
                RequireDualCoverage(replay, observed.Edges, mode, token);
        }
        if (options.ContainsKey("--dual-elastic-vectors"))
        {
            if (observed.Edges.IsDefault || observed.Edges.Length is < 5 or > 4096)
                throw new InvalidDataException("FG-08/09-EXT03: Expected a bounded EXT03 trace.");
            var postEdges = ImmutableArray.CreateBuilder<DualElasticPostEdge>(observed.Edges.Length);
            RequireCoverage(DualElasticTransferReplay.Replay(plan, expected.Workers, observed.Edges,
                (_, sample) => postEdges.Add(sample), token));
            return InspectDualElasticExt03(plan, dual, originalBytes, invocation, observed.Edges,
                postEdges.MoveToImmutable(), options, token);
        }
        var result = DualElasticTransferReplay.Replay(plan, expected.Workers, observed.Edges, token);
        RequireCoverage(result);
        token.ThrowIfCancellationRequested();
        return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
        {
            schema = "cw.dual-elastic-inspection/v1", status = "CandidateOnly",
            originalInvocation = invocation, currentInvocation = plan.Invocation,
            plan.RequestSha256, plan.SnapshotSha256, coreHwirSha256 = plan.HwirSha256,
            coreRtlSha256 = plan.RtlSha256, workerSha256 = plan.WrapperSha256,
            topSha256 = dual.Sha256, exportSha256 = exportPin, expectationsSha256 = expectationsPin, traceSha256 = tracePin,
            result.Accepted, result.Retired, result.Dropped, result.Edges,
            result.ContendedGrants, result.SharedStallEdges, result.ResetEdges,
            observation = "Matched", publication = "NotRun", qualification = "NotRun", independentlyVerified = false
        }, JsonSerializerOptions.Web));
    }
}
