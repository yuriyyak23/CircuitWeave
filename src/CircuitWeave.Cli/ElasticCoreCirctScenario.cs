using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Bind independently supplied elastic transactions and EXT03 samples to the issued wrapper.</summary>
internal static class ElasticCoreCirctScenario
{
    internal sealed record Prepared(ExternalSimulationScenario Scenario, string PlanSha256, string ClockSha256,
        string HarnessSha256, string DriverSha256, ElasticTransferReplayResult Transfers);

    internal sealed record Expectations(string Schema, string ReportSha256, string SvReceiptSha256,
        ElasticTransferInputs TransferInputs, ImmutableArray<ExternalSimulationVector> Vectors);

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 32
    };

    internal const int MaximumExpectationBytes = 8 * 1024 * 1024;

    internal static Expectations DecodeExpectations(byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = Strict.MaxDepth });
        int tokens = 0;
        while (reader.Read())
        {
            if (++tokens > 2_000_000) throw new InvalidDataException("Elastic expectations exceed the token budget.");
            if ((tokens & 4095) == 0) token.ThrowIfCancellationRequested();
        }
        var result = JsonSerializer.Deserialize<Expectations>(bytes, Strict) ??
            throw new InvalidDataException("Missing elastic expectations.");
        token.ThrowIfCancellationRequested();
        return result;
    }

    internal static Prepared Prepare(ElasticHandshakePlan plan, Guid originalInvocation, string reportSha256,
        string svReceiptSha256, string expectationPath, string expectationSha256, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Require(originalInvocation != Guid.Empty && ExternalSimulationDigests.IsSha256(reportSha256) &&
            ExternalSimulationDigests.IsSha256(svReceiptSha256), "Invalid export identity.");
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(expectationPath, expectationSha256, MaximumExpectationBytes, token);
        var expected = DecodeExpectations(bytes, token);
        Require(expected.Schema == "circuitweave.elastic-core-pair-expectations/v1" &&
            expected.ReportSha256 == reportSha256 && expected.SvReceiptSha256 == svReceiptSha256 &&
            expected.TransferInputs is { } && expected.TransferInputs.Invocation == originalInvocation &&
            expected.TransferInputs.WrapperSha256 == plan.WrapperSha256 &&
            !expected.TransferInputs.Trace.IsDefault && expected.TransferInputs.Trace.Length is >= 5 and <= 4096 &&
            !expected.Vectors.IsDefault && expected.Vectors.Length == 2 * expected.TransferInputs.Trace.Length - 1,
            "Expected pinned wrapper transactions and 5–4096 rising edges.");

        var replay = plan.ReplayTransfersWithPostEdges(expected.TransferInputs with { Invocation = plan.Invocation }, token);
        Require(replay.Transfers.Retired > 0, "At least one transaction must retire.");
        var clock = plan.Ports.Single(p => p.Kind == HwSignalKind.Clock).Name;
        var reset = plan.Ports.Single(p => p.Kind == HwSignalKind.Reset).Name;
        var contract = new ExternalClockedPairContract(clock, reset) { PreEdgeHandshake = true };
        CheckTransferVectors(expected, plan.Ports, contract, token, replay);

        // Validate port coverage, value widths and stable setup for the generated harness.
        var scenario = new ExternalSimulationScenario(plan.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
            p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray(),
            expected.Vectors, true, ExternalSimulationDigests.ClockedPairContractText(contract)) { ClockedPair = contract };
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(plan.WrapperModule, scenario);
        return new(scenario, ExternalSimulationDigests.PlanSha256(scenario), ExternalSimulationDigests.ClockSha256(scenario),
            artifacts.HarnessSha256, artifacts.DriverSha256, replay.Transfers);
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("FG09-ELASTIC-CORE-PAIR: " + reason);
    }

    internal static void CheckTransferVectors(Expectations expected, IReadOnlyList<HwPortContract> ports,
        ExternalClockedPairContract contract, CancellationToken token, ElasticTransferReplayWithPostEdges? replay = null)
    {
        var inputPorts = ports.Where(p => p.Direction == HwPortDirection.Input &&
            p.Kind is not (HwSignalKind.Clock or HwSignalKind.Reset) &&
            p.Name is not (HwClockedProfiles.ValidInput or "out_ready")).ToArray();
        var outputPorts = ports.Where(p => p.Direction == HwPortDirection.Output &&
            p.Name is not (HwClockedProfiles.ValidOutput or "in_ready")).ToArray();
        static string Bit(bool value) => value ? "1" : "0";
        static string Hex(string bits, int width)
        {
            if (bits is null || width is < 1 or > 64 || bits.Length != width || bits.Any(c => c is not ('0' or '1')))
                throw new InvalidDataException("Invalid elastic payload bits.");
            return Convert.ToUInt64(bits, 2).ToString("x" + ((width + 3) / 4).ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
        }
        static void Equal(IReadOnlyDictionary<string, string> map, string port, string value)
        {
            if (map is null || !map.TryGetValue(port, out string? actual) || actual != value)
                throw new InvalidDataException($"FG09-ELASTIC-CORE-PAIR: Elastic vector differs at port {port}.");
        }
        void CheckOutput(ExternalSimulationVector vector, bool ready, bool valid, ElasticTransferTuple? payload)
        {
            Equal(vector.ExpectedOutputs, "in_ready", Bit(ready));
            Equal(vector.ExpectedOutputs, HwClockedProfiles.ValidOutput, Bit(valid));
            if (!valid) return;
            Require(payload is not null && !payload.Fields.IsDefault && payload.Fields.Length == outputPorts.Length,
                "Missing valid output payload.");
            for (int p = 0; p < outputPorts.Length; p++)
                Equal(vector.ExpectedOutputs, outputPorts[p].Name, Hex(payload!.Fields[p], outputPorts[p].Type.Width));
        }

        for (int i = 0; i < expected.TransferInputs.Trace.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = expected.TransferInputs.Trace[i];
            var pre = expected.Vectors[i == 0 ? 0 : 2 * i - 1];
            var post = expected.Vectors[2 * i];
            Require(row is not null && pre is not null && post is not null, "Missing edge or vector.");
            Equal(pre!.Inputs, contract.ClockPort, i == 0 ? "1" : "0");
            Equal(post!.Inputs, contract.ClockPort, "1");
            Equal(pre.Inputs, contract.ResetPort, Bit(row!.Reset));
            Equal(pre.Inputs, "out_ready", Bit(row.OutReady));
            Equal(pre.Inputs, HwClockedProfiles.ValidInput, Bit(row.InValid));
            if (row.InValid && (!row.Reset || row.Input is not null))
            {
                Require(row.Input is not null && !row.Input.Fields.IsDefault && row.Input.Fields.Length == inputPorts.Length,
                    "Missing valid input payload.");
                for (int p = 0; p < inputPorts.Length; p++)
                    Equal(pre.Inputs, inputPorts[p].Name, Hex(row.Input!.Fields[p], inputPorts[p].Type.Width));
            }
            CheckOutput(pre, row.InReady, row.OutValid, row.Output);
            if (replay is not null)
            {
                var postEdge = replay.PostEdges[i];
                CheckOutput(post, postEdge.InReady, postEdge.OutValid, postEdge.Output);
            }
        }
    }
}
