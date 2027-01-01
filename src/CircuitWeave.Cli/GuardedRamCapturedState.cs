using System.Globalization;
using System.Numerics;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Projects captured public state-probe outputs after the caller has replayed the exact capture.</summary>
internal static class GuardedRamCapturedState
{
    internal static object Describe(GuardedRamRtlInspectCommand.Prepared native,
        ExternalSimulationRequest request, ExternalSimulationObservation capture, CancellationToken token)
    {
        if (!native.StateProbe || native.Bank is not int bank)
            throw new InvalidDataException("FG14-GUARDED-BANK: Expected the public state probe.");
        byte[] resetBank = GuardedRamBankObservation.RequireResetBank(native);
        int cells = resetBank.Length;
        var scenario = request.Scenario ?? throw new InvalidDataException("Missing state probe scenario.");
        var outputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        int edges = (scenario.Vectors.Count + 1) / 2;
        var snapshots = new byte[edges][];
        var events = new List<object>();
        for (int edge = 0; edge < edges; edge++)
        {
            token.ThrowIfCancellationRequested();
            var sample = capture.Samples[edge * 2];
            var packed = BigInteger.Parse("0" + sample.ActualHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            var observed = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = outputs.Length - 1; i >= 0; i--)
            {
                var port = outputs[i];
                ulong value = (ulong)(packed & ((BigInteger.One << port.Width) - 1));
                observed.Add(port.Name, value.ToString("x", CultureInfo.InvariantCulture));
                packed >>= port.Width;
            }
            if (packed != BigInteger.Zero) throw new InvalidDataException("Invalid aggregate capture width.");
            var state = new byte[cells];
            for (int cell = 0; cell < cells; cell++)
            {
                ulong chunk = Convert.ToUInt64(observed[GuardedRamWriteProbe.PortName(cell / 6)], 16);
                state[cell] = (byte)((chunk >> (10 * (cell % 6))) & 255);
            }
            snapshots[edge] = state;
            foreach (var (cell, data) in GuardedRamRtlInspectCommand.DecodeWriteProbe(observed, cells, stateProbe: true))
            {
                if (native.IntentProbe)
                {
                    int intent = Convert.ToInt32(observed["cw_write_intent"], 16);
                    events.Add(new { risingEdge = edge, cell, preEdgeData = intent & 255, postEdgeData = data });
                }
                else events.Add(new { risingEdge = edge, cell, postEdgeData = data });
            }
        }
        return new
        {
            bank, cells, edges, rtlSha256 = request.RtlSetDigest, capture.ToolInvocationSha256, resetBank,
            postEdge = snapshots, writeEvents = events, observationScope = native.IntentProbe
                ? "registered-write-intent-and-post-edge-q" : "registered-write-flags-and-post-edge-q"
        };
    }
}
