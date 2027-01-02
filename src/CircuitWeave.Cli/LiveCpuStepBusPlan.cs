using System.Globalization;
using System.Text;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal sealed record LiveCpuStepBusArtifacts(string ModuleName, string Profile, string HwirSha256, byte[] NativeRtl,
    string NativeRtlSha256, string PlanSha256, string ClockSha256, string HarnessSha256, string DriverSha256,
    int EdgeCount, int SampleCount, ExternalSimulationScenario Scenario, CpuWindowPlan Calendar)
{
    internal object Describe() => new
    {
        schema = "circuitweave.live-cpu-step-bus-plan/v1", status = "CandidateOnly", publication = "NotRun",
        verification = "NotRun", sourceScope = "HWIR-derived", profile = Profile, hwirSha256 = HwirSha256,
        top = ModuleName, nativeRtlBytes = Convert.ToBase64String(NativeRtl), nativeRtlSha256 = NativeRtlSha256,
        planSha256 = PlanSha256, clockSha256 = ClockSha256, harnessSha256 = HarnessSha256, driverSha256 = DriverSha256,
        edgeCount = EdgeCount, sampleCount = SampleCount, scenario = Scenario
    };
}

/// <summary>Prepare an EXT03 plan from the actual live Step register trace.</summary>
internal static class LiveCpuStepBusPlan
{
    internal static LiveCpuStepBusArtifacts Build(HwValidatedDesign design, byte[] hwir, string hwirSha256,
        string profile, IReadOnlyList<LiveCpuStepBusEdge> edges, CpuWindowPlan calendar, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(hwir);
        ArgumentNullException.ThrowIfNull(edges);
        token.ThrowIfCancellationRequested();
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException("T29-LIVE-STEP-PLAN: " + message);
        }

        Require(LiveCpuStepReplay.SupportsBusProfile(profile) &&
            ExternalSimulationDigests.Sha256(hwir) == hwirSha256 &&
            new CanonicalHwirSerializer().Serialize(design).SequenceEqual(hwir), "HWIR or profile differs.");
        var module = design.Design.Modules.Single();
        var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        Require(registers.Length > 0 && registers.All(r => r.Reset is
            { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } &&
            r.Enable is not null && r.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold),
            "Expected synchronous reset-priority and enabled registers.");
        string clock = registers[0].Clock;
        string reset = registers[0].Reset!.Signal;
        string enable = registers[0].Enable!;
        Require(registers.All(r => r.Clock == clock && r.Reset!.Signal == reset && r.Enable == enable),
            "Expected a common clock, reset and enable.");
        var ports = module.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
            p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray();
        var inputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Input &&
            p.Name != clock && p.Name != reset && p.Name != enable).ToDictionary(p => p.Name, p => p.Width, StringComparer.Ordinal);
        var outputs = ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .ToDictionary(p => p.Name, p => p.Width, StringComparer.Ordinal);
        Require(ports.Count(p => p.Direction == ExternalSimulationDirection.Input &&
            p.Name is not null && (p.Name == clock || p.Name == reset || p.Name == enable) && p.Width == 1) == 3 &&
            clock != reset && clock != enable && reset != enable && edges.Count is >= 5 and <= 4096,
            "Invalid control ports or edge count.");

        static string Hex(ulong value, int width)
        {
            if (width is < 1 or > 64 || (width < 64 && (value >> width) != 0))
                throw new InvalidDataException("T29-LIVE-STEP-PLAN: Port value exceeds its width.");
            return value.ToString("x" + ((width + 3) / 4).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }
        static Dictionary<string, string> Map(IReadOnlyDictionary<string, ulong> values, Dictionary<string, int> widths)
        {
            if (values is null || values.Count != widths.Count || values.Keys.Any(k => !widths.ContainsKey(k)))
                throw new InvalidDataException("T29-LIVE-STEP-PLAN: Incorrect port coverage.");
            return values.OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToDictionary(p => p.Key, p => Hex(p.Value, widths[p.Key]), StringComparer.Ordinal);
        }

        var samples = new List<ExternalSimulationVector>(2 * edges.Count - 1);
        Dictionary<string, string>? previous = null;
        for (int i = 0; i < edges.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var edge = edges[i] ?? throw new InvalidDataException("T29-LIVE-STEP-PLAN: Missing edge.");
            Require(i != 0 || edge.Reset, "First edge must reset.");
            var data = Map(edge.Inputs, inputs);
            data.Add(reset, edge.Reset ? "1" : "0");
            data.Add(enable, edge.Enabled ? "1" : "0");
            var q = Map(edge.Outputs, outputs);
            if (previous is not null)
            {
                var low = new Dictionary<string, string>(data, StringComparer.Ordinal) { [clock] = "0" };
                samples.Add(new(low, previous));
            }
            data.Add(clock, "1");
            samples.Add(new(data, q));
            previous = q;
        }

        var contract = new ExternalClockedPairContract(clock, reset);
        var scenario = new ExternalSimulationScenario(ports, samples, true,
            ExternalSimulationDigests.ClockedPairContractText(contract)) { ClockedPair = contract };
        string sv = new ClockedRegisterSystemVerilogEmitter().Emit(design);
        byte[] rtl = Encoding.UTF8.GetBytes(sv);
        Require(rtl.Length is > 0 and <= 8 * 1024 * 1024, "Native RTL exceeds the EXT03 byte budget.");
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(module.Name, scenario);
        return new(module.Name, profile, hwirSha256, rtl, ExternalSimulationDigests.Sha256(rtl),
            ExternalSimulationDigests.PlanSha256(scenario), ExternalSimulationDigests.ClockSha256(scenario),
            artifacts.HarnessSha256, artifacts.DriverSha256, edges.Count, samples.Count, scenario, calendar);
    }
}
