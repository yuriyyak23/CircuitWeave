using System.Text.Json;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Compares independently captured post-edge bank snapshots to an already verified write probe scenario.</summary>
internal static class GuardedRamBankObservation
{
    private sealed record Observation(string Schema, string PlanSha256, int Bank, Dictionary<string, Side> Sides);
    private sealed record Side(string CaptureSha256, string RtlSha256, string InvocationSha256, byte[][] PostEdge,
        string? WaveformSha256 = null);

    private static InvalidDataException Refuse(string reason) => new("FG14-GUARDED-BANK: " + reason);

    internal static Dictionary<string, int> Verify(string path, string pin, string planPin,
        GuardedRamRtlInspectCommand.Prepared native,
        IReadOnlyDictionary<string, ExternalSimulationRequest> requests,
        IReadOnlyDictionary<string, ExternalSimulationObservation> captures,
        IReadOnlyDictionary<string, string> capturePins, CancellationToken token)
    {
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(path, pin, 2 * 1024 * 1024, token);
        var observed = JsonSerializer.Deserialize<Observation>(bytes, ClockedParityCommand.Strict)
            ?? throw Refuse("Missing bank observation.");
        byte[] resetBank = RequireResetBank(native);
        if (observed.Schema != "circuitweave.ram-guarded-bank-observation/v1" ||
            observed.PlanSha256 != planPin || observed.Bank != native.Bank ||
            observed.Sides is null || observed.Sides.Count != requests.Count)
            throw Refuse("Bank, reset state or plan lineage differs.");

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, request) in requests)
        {
            token.ThrowIfCancellationRequested();
            var scenario = request.Scenario ?? throw Refuse("Missing simulation scenario.");
            int edges = (scenario.Vectors.Count + 1) / 2;
            if (!observed.Sides.TryGetValue(name, out var side) || side is null ||
                side.CaptureSha256 != capturePins[name] || side.RtlSha256 != request.RtlSetDigest ||
                side.InvocationSha256 != captures[name].ToolInvocationSha256 ||
                side.WaveformSha256 != captures[name].WaveformSha256 ||
                side.PostEdge is null || side.PostEdge.Length != edges)
                throw Refuse($"Capture lineage or snapshot count differs for {name}.");

            result.Add(name, CheckSnapshots(scenario, resetBank, side.PostEdge, name, token, native.StateProbe));
        }
        return result;
    }

    internal static byte[] RequireResetBank(GuardedRamRtlInspectCommand.Prepared native)
    {
        if (native.Bank is null || native.Shared.ResetBank is not { Length: >= 1 and <= 16 } resetBank ||
            native.Separate.ResetBank is not { } separateReset || !resetBank.AsSpan().SequenceEqual(separateReset))
            throw Refuse("Selected bank or reset image differs.");
        return resetBank;
    }

    internal static int CheckSnapshots(ExternalSimulationScenario scenario, byte[] resetBank,
        byte[][] snapshots, string name, CancellationToken token, bool stateProbe = false)
    {
        int edges = (scenario.Vectors.Count + 1) / 2;
        if (snapshots.Length != edges) throw Refuse($"Snapshot count differs for {name}.");
        var state = (byte[])resetBank.Clone();
        for (int edge = 0; edge < edges; edge++)
        {
            token.ThrowIfCancellationRequested();
            var sample = scenario.Vectors[2 * edge];
            if (sample.Inputs["reset"] == "1")
                resetBank.CopyTo(state, 0);
            else if (sample.Inputs["enable"] == "1")
                foreach (var (cell, data) in GuardedRamRtlInspectCommand.DecodeWriteProbe(sample.ExpectedOutputs, state.Length, stateProbe))
                    state[cell] = (byte)data;
            if (snapshots[edge] is not { } snapshot || !state.AsSpan().SequenceEqual(snapshot))
                throw Refuse($"Bank state differs for {name} at edge {edge}.");
        }
        return edges;
    }
}
