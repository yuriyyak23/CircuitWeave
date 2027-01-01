using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Builds a pin-ready EXT03 scenario for the unmodified transaction RTL ports.</summary>
internal sealed class GuardedRamRtlPlan(HwModule module, byte[] rtl, TransactionFsmTiming timing)
{
    private readonly ExternalSimulationPort[] ports = module.Ports.Select(p => new ExternalSimulationPort(
        p.Name, p.Type.Width, p.Direction == HwPortDirection.Input
            ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray();
    private readonly HwPortContract[] arguments = module.Ports.Where(p => p.Direction == HwPortDirection.Input &&
        p.Name != timing.ClockPort && p.Name != timing.EnablePort && p.Name != "reset").ToArray();
    private readonly HwPortContract result = module.Ports.Single(p => p.Direction == HwPortDirection.Output &&
        p.Name != timing.CompletionPort);
    private readonly List<ExternalSimulationVector> samples = [];
    private Dictionary<string, string>? previous;

    internal void Add(bool reset, bool enable, IReadOnlyList<ulong> inputs, bool valid, ulong bits)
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
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(module.Name, scenario);
        return new
        {
            top = module.Name, rtlBytes = rtl, rtlSha256 = ExternalSimulationDigests.Sha256(rtl),
            planSha256 = ExternalSimulationDigests.PlanSha256(scenario),
            clockSha256 = ExternalSimulationDigests.ClockSha256(scenario),
            artifacts.HarnessSha256, artifacts.DriverSha256, sampleCount = samples.Count, scenario
        };
    }
}
