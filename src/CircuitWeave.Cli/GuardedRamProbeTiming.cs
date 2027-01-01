using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Binds a cold Core replay to the exact guarded write probe plan presented to Host.</summary>
internal static class GuardedRamProbeTiming
{
    private const int MaximumReceiptBytes = 32 * 1024;
    private const string Schema = "circuitweave.ram-guarded-pair-write-probe-timing/v1";
    private const string PlanSchema = "circuitweave.ram-guarded-pair-write-probe-plan/v1";

    private sealed record Side(string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256,
        string NativeRtlSha256, string ProbeRtlSha256, string ScenarioSha256, string ClockSha256);

    private sealed record Context(string PairPinsSha256, string VectorsSha256, string RequestSha256, string SnapshotSha256,
        string BirCheckpointSha256, string BirSha256, Side Shared, Side Separate);

    private sealed record Receipt(string Schema, string Status, string Timing, string PlanSha256, Context Context,
        string ProducerImageSha256, string ProducerSourceSnapshotSha256);

    internal static string Compare(ReadOnlyMemory<byte> regenerated, byte[] submitted, string submittedSha256,
        string imageSha256, string sourceSha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var supplied = Parse(submitted);
        using var replayed = Parse(regenerated);
        var context = ReadContext(supplied.RootElement);
        if (!ExternalSimulationDigests.IsSha256(imageSha256) || !ExternalSimulationDigests.IsSha256(sourceSha256) ||
            !SamePlan(supplied.RootElement, replayed.RootElement))
            throw new InvalidDataException("FG14-GUARDED-PLAN-TIMING: Plan differs from the cold allocation/BIR replay.");

        var receipt = new Receipt(Schema, "CandidateOnly", "MatchedColdReplay", submittedSha256, context,
            imageSha256, sourceSha256);
        token.ThrowIfCancellationRequested();
        return JsonSerializer.Serialize(receipt, JsonSerializerOptions.Web);
    }

    internal static void Require(string planPath, string planPin, string receiptPath, string receiptPin, CancellationToken token)
    {
        var bytes = CpuWindowInspectCommand.ReadPinnedJson(receiptPath, receiptPin, MaximumReceiptBytes, token);
        var receipt = JsonSerializer.Deserialize<Receipt>(bytes, ClockedParityCommand.Strict)
            ?? throw new InvalidDataException("FG14-GUARDED-PLAN-TIMING: Missing Core timing receipt.");
        using var plan = Parse(CpuWindowInspectCommand.ReadPinnedJson(planPath, planPin,
            GuardedRamRtlInspectCommand.MaximumPlanBytes, token));
        if (receipt.Schema != Schema || receipt.Status != "CandidateOnly" || receipt.Timing != "MatchedColdReplay" ||
            receipt.PlanSha256 != planPin || receipt.Context != ReadContext(plan.RootElement) ||
            !ExternalSimulationDigests.IsSha256(receipt.ProducerImageSha256) ||
            !ExternalSimulationDigests.IsSha256(receipt.ProducerSourceSnapshotSha256))
            throw new InvalidDataException("FG14-GUARDED-PLAN-TIMING: Core timing receipt differs from the pinned plan.");
        token.ThrowIfCancellationRequested();
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes) =>
        JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });

    private static Context ReadContext(JsonElement plan)
    {
        string? schema = plan.GetProperty("schema").GetString();
        bool intentProbe = schema == "circuitweave.ram-guarded-pair-write-probe-plan/v3";
        bool stateProbe = intentProbe || schema == "circuitweave.ram-guarded-pair-write-probe-plan/v2";
        if ((!stateProbe && schema != PlanSchema) ||
            plan.GetProperty("status").GetString() != "CandidateOnly" ||
            plan.GetProperty("observationScope").GetString() != (intentProbe ? "return-valid-write-intent-state-probe" : stateProbe ? "return-valid-write-state-probe" : "return-valid-write-probe") ||
            !ValidInvocations(plan))
            throw new InvalidDataException("FG14-GUARDED-PLAN-TIMING: Expected a native write probe plan.");
        return new(Pin(plan, "pinsSha256"), Pin(plan, "vectorsSha256"), Pin(plan, "requestSha256"),
            Pin(plan, "snapshotSha256"), Pin(plan, "birCheckpointSha256"), Pin(plan, "birSha256"),
            ReadSide(plan.GetProperty("shared")), ReadSide(plan.GetProperty("separate")));
    }

    private static Side ReadSide(JsonElement side)
    {
        var pins = side.GetProperty("pins");
        var simulation = side.GetProperty("simulation");
        return new(Pin(pins, "architectureCheckpointSha256"), Pin(pins, "hwirCheckpointSha256"),
            Pin(pins, "hwirSha256"), Pin(pins, "rtlSha256"), Pin(simulation, "rtlSha256"),
            Pin(simulation, "planSha256"), Pin(simulation, "clockSha256"));
    }

    private static string Pin(JsonElement value, string name)
    {
        string? pin = value.GetProperty(name).GetString();
        return ExternalSimulationDigests.IsSha256(pin) ? pin! :
            throw new InvalidDataException("FG14-GUARDED-PLAN-TIMING: Invalid plan pin " + name + ".");
    }

    private static bool ValidInvocations(JsonElement plan)
    {
        Guid shared = plan.GetProperty("shared").GetProperty("invocation").GetGuid();
        Guid separate = plan.GetProperty("separate").GetProperty("invocation").GetGuid();
        return shared != Guid.Empty && separate != Guid.Empty && shared != separate;
    }

    private static bool SamePlan(JsonElement supplied, JsonElement replayed)
    {
        // A replay has fresh compilation invocation IDs. All other fields must
        // match, including the complete sampled scenario, raw RTL and HWIR.
        static void DropInvocations(JsonObject plan)
        {
            plan["shared"]!.AsObject().Remove("invocation");
            plan["separate"]!.AsObject().Remove("invocation");
        }

        if (!ValidInvocations(replayed)) return false;
        var left = JsonObject.Create(supplied)!;
        var right = JsonObject.Create(replayed)!;
        DropInvocations(left);
        DropInvocations(right);
        return JsonNode.DeepEquals(left, right);
    }
}
