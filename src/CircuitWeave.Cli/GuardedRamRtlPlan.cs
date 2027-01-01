using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Builds a pin-ready EXT03 scenario for the transaction RTL and optional write probe.</summary>
internal sealed class GuardedRamRtlPlan(HwModule module, byte[] rtl, TransactionFsmTiming timing,
    GuardedRamWriteProbe? probe = null)
{
    private readonly ExternalSimulationPort[] ports = (probe?.Module ?? module).Ports.Select(p => new ExternalSimulationPort(
        p.Name, p.Type.Width, p.Direction == HwPortDirection.Input
            ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray();
    private readonly HwPortContract[] arguments = module.Ports.Where(p => p.Direction == HwPortDirection.Input &&
        p.Name != timing.ClockPort && p.Name != timing.EnablePort && p.Name != "reset").ToArray();
    private readonly HwPortContract result = module.Ports.Single(p => p.Direction == HwPortDirection.Output &&
        p.Name != timing.CompletionPort);
    private readonly List<ExternalSimulationVector> samples = [];
    private Dictionary<string, string>? previous;
    private readonly byte[]? bankState = probe?.ResetBank?.ToArray();

    internal int? ProbeBank => probe?.Bank;

    internal void Add(bool reset, bool enable, IReadOnlyList<ulong> inputs, bool valid, ulong bits,
        IReadOnlyList<GuardedRamTrace.Store>? writes)
    {
        if (inputs.Count != arguments.Length && !reset)
            throw new InvalidDataException("FG14-GUARDED-PLAN: Input arity differs from the RTL ports.");
        var levels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["reset"] = reset ? "1" : "0",
            [timing.EnablePort] = enable ? "1" : "0"
        };
        for (int i = 0; i < arguments.Length; i++)
            levels.Add(arguments[i].Name, Hex(reset ? 0 : inputs[i], arguments[i].Type.Width));
        if (previous is not null)
            samples.Add(new(new Dictionary<string, string>(levels, StringComparer.Ordinal) { [timing.ClockPort] = "0" },
                previous));
        levels.Add(timing.ClockPort, "1");
        previous = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [timing.CompletionPort] = valid ? "1" : "0",
            [result.Name] = Hex(bits, result.Type.Width)
        };
        if (probe is not null)
        {
            if (reset && bankState is not null) probe.ResetBank!.CopyTo(bankState, 0);
            var cells = new ulong[probe.Cells];
            ulong intent = 0;
            foreach (var write in writes ?? [])
            {
                if (write.Bank != probe.Bank) continue;
                if ((bankState is not null && (reset || !enable)) ||
                    write.Address < 0 || write.Address >= cells.Length || write.Data is < 0 or > 255 ||
                    cells[write.Address] != 0)
                    throw new InvalidDataException("FG14-GUARDED-PLAN: Invalid or repeated write for the selected probe bank.");
                cells[write.Address] = 256UL | (ulong)write.Data;
                if (probe.IntentProbe)
                {
                    if (intent != 0) throw new InvalidDataException("FG14-GUARDED-PLAN: Multiple write intents.");
                    intent = 4096UL | ((ulong)write.Address << 8) | (uint)write.Data;
                }
                if (bankState is not null) bankState[write.Address] = (byte)write.Data;
            }
            if (bankState is not null)
                for (int i = 0; i < cells.Length; i++) cells[i] |= bankState[i];
            for (int first = 0; first < cells.Length; first += 6)
            {
                int count = Math.Min(6, cells.Length - first);
                ulong packed = 0;
                for (int i = 0; i < count; i++) packed |= cells[first + i] << (10 * i);
                previous.Add(GuardedRamWriteProbe.PortName(first / 6), Hex(packed, 10 * count));
            }
            if (probe.IntentProbe) previous.Add("cw_write_intent", Hex(intent, 14));
        }
        samples.Add(new(levels, previous));
    }

    private static string Hex(ulong value, int width)
    {
        if (width is < 1 or > 64 || width < 64 && value >> width != 0)
            throw new InvalidDataException("FG14-GUARDED-PLAN: Vector value exceeds its RTL port width.");
        return value.ToString("x" + ((width + 3) / 4).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    internal object Describe()
    {
        var clock = new ExternalClockedPairContract(timing.ClockPort, "reset");
        var scenario = new ExternalSimulationScenario(ports, samples, true,
            ExternalSimulationDigests.ClockedPairContractText(clock)) { ClockedPair = clock };
        string top = probe?.Module.Name ?? module.Name;
        byte[] simulationRtl = probe?.Rtl ?? rtl;
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(top, scenario);
        return new
        {
            top, rtlBytes = simulationRtl, rtlSha256 = ExternalSimulationDigests.Sha256(simulationRtl),
            nativeRtlBytesLength = probe is null ? (int?)null : rtl.Length,
            planSha256 = ExternalSimulationDigests.PlanSha256(scenario),
            clockSha256 = ExternalSimulationDigests.ClockSha256(scenario),
            artifacts.HarnessSha256, artifacts.DriverSha256, sampleCount = samples.Count, scenario
        };
    }
}
