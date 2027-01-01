using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Check an independently supplied RAM observation against the live Step bus contract.</summary>
internal static class LiveCpuStepMemoryObservation
{
    private sealed record Event(int RisingEdge, string Kind, ushort Address, byte Data);
    private sealed record Observation(string Schema, Guid AttemptId, string RequestSha256, string CpuInputSha256,
        string SnapshotSha256, string ExpectationSha256, string Profile, string HwirSha256, string NativeRtlSha256,
        string PlanSha256, string ClockSha256, string Top, string HostProfileSha256, string RtlCaptureSha256,
        string ExpectedSha256, string ResetPolicy, string InitialImageSha256, string FinalImageSha256,
        ImmutableArray<Event> Events);

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Web)
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 16
    };

    internal static object Check(CpuLiveStepInspectCommand.HostProfile host, LiveCpuStepBusArtifacts plan,
        CpuWindowCapturedInput input, string hostPin, string capturePin, string expectedPin,
        string observationPath, string observationPin, CancellationToken token)
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidDataException("T29-LIVE-STEP-MEMORY: " + reason);
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        Require(host.Profile is "reset-before-store" or "reset-after-store", "Unsupported memory observation profile.");
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(observationPath, observationPin, 1024 * 1024, token);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = Strict.MaxDepth });
        int tokens = 0;
        while (reader.Read())
        {
            if (++tokens > 160_000) throw new InvalidDataException("Memory observation exceeds the token budget.");
            if ((tokens & 4095) == 0) token.ThrowIfCancellationRequested();
        }
        var observed = JsonSerializer.Deserialize<Observation>(bytes, Strict) ??
            throw new InvalidDataException("Missing memory observation.");
        Require(observed.Schema == "circuitweave.live-cpu-step-memory-observation/v1" &&
            observed.AttemptId == host.AttemptId && input.AttemptId == host.AttemptId &&
            observed.RequestSha256 == host.RequestSha256 && observed.CpuInputSha256 == host.CpuInputSha256 &&
            observed.SnapshotSha256 == host.SnapshotSha256 && observed.ExpectationSha256 == host.ExpectationSha256 &&
            observed.Profile == host.Profile && observed.HwirSha256 == plan.HwirSha256 &&
            observed.NativeRtlSha256 == plan.NativeRtlSha256 && observed.PlanSha256 == plan.PlanSha256 &&
            observed.ClockSha256 == plan.ClockSha256 && observed.Top == plan.ModuleName &&
            observed.HostProfileSha256 == hostPin && observed.RtlCaptureSha256 == capturePin &&
            observed.ExpectedSha256 == expectedPin && observed.ResetPolicy == "accept-on-enable-without-reset" &&
            input.InitialImage is { Length: 65_536 } && observed.InitialImageSha256 == Hash(input.InitialImage) &&
            !observed.Events.IsDefault && observed.Events.Length <= plan.EdgeCount,
            "Memory observation identities or initial image differ.");

        int latency = input.Target.Memory.ReadLatencyCycles;
        Require(latency is >= 0 and <= 30 && plan.EdgeCount is >= 2 and <= 4096 &&
            plan.Scenario.Vectors.Count == 2 * plan.EdgeCount - 1, "Unsupported memory calendar.");
        var contract = plan.Scenario.ClockedPair ?? throw new InvalidDataException("Missing clock contract.");
        byte[] image = input.InitialImage.ToArray();
        var pending = new Dictionary<int, byte>();
        int eventIndex = 0, reads = 0, writes = 0, resets = 0;
        string Bit(IReadOnlyDictionary<string, string> map, string port) =>
            map.TryGetValue(port, out string? value) ? value : throw new InvalidDataException("Missing bus port " + port);
        ulong Number(IReadOnlyDictionary<string, string> map, string port) =>
            ulong.Parse(Bit(map, port), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        void MatchEvent(int edge, string kind, ushort address, byte data)
        {
            Require(eventIndex < observed.Events.Length, "Missing accepted memory event.");
            var actual = observed.Events[eventIndex++];
            Require(actual is not null && actual.RisingEdge == edge && actual.Kind == kind &&
                actual.Address == address && actual.Data == data, "Accepted memory event differs.");
        }

        for (int edge = 0; edge < plan.EdgeCount; edge++)
        {
            token.ThrowIfCancellationRequested();
            var high = plan.Scenario.Vectors[2 * edge];
            bool reset = Bit(high.Inputs, contract.ResetPort) == "1";
            bool enable = Bit(high.Inputs, "enable") == "1";
            if (edge == 0)
            {
                Require(reset, "First edge must reset.");
                continue;
            }
            var prior = plan.Scenario.Vectors[2 * edge - 2].ExpectedOutputs;
            var low = plan.Scenario.Vectors[2 * edge - 1];
            Require(prior.Count == low.ExpectedOutputs.Count &&
                prior.All(p => low.ExpectedOutputs.TryGetValue(p.Key, out string? value) && value == p.Value),
                "Low sample differs from pre-edge Q.");
            bool request = Bit(prior, "request") == "1";
            bool write = Bit(prior, "write") == "1";
            Require(!write || request, "Write without request.");
            if (reset)
            {
                resets++;
                Require(enable && (host.Profile == "reset-before-store" ? write && writes == 0 :
                    !write && writes == 1), "Reset does not match the selected store boundary.");
                pending.Clear();
                continue;
            }
            if (!enable) continue;
            if (request)
            {
                ushort address = checked((ushort)Number(prior, "address"));
                if (write)
                {
                    byte data = checked((byte)Number(prior, "write_data"));
                    MatchEvent(edge, "write", address, data);
                    image[address] = data;
                    writes++;
                }
                else
                {
                    byte data = image[address];
                    MatchEvent(edge, "read", address, data);
                    Require(pending.TryAdd(checked(edge + latency), data), "Read responses overlap.");
                    reads++;
                }
            }
            bool due = pending.Remove(edge, out byte response);
            Require((Bit(high.Inputs, "response_valid") == "1") == due &&
                (!due || Number(high.Inputs, "read_data") == response), "Read response differs from the memory image or latency.");
        }
        string finalImage = Hash(image);
        Require(resets == 1 && writes == (host.Profile == "reset-after-store" ? 1 : 0) &&
            pending.Count == 0 && eventIndex == observed.Events.Length && finalImage == observed.FinalImageSha256,
            "Memory event count, reset boundary or final image differs.");
        token.ThrowIfCancellationRequested();
        return new
        {
            memoryContract = "Matched", memoryObservationSha256 = observationPin,
            initialImageSha256 = observed.InitialImageSha256, finalImageSha256 = finalImage,
            reads, writes
        };
    }
}
