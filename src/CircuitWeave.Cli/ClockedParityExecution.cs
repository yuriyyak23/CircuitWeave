using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Approval material for one pair. Tool and workspace approval remain with the host.</summary>
public sealed record ClockedParityPlan(Guid Invocation, string ModuleName, string ExportSha256,
    string ExpectedSha256, string NativeRtlSha256, string CirctRtlSha256, string PlanSha256,
    string ClockSha256, int EdgeCount, int SampleCount)
{
    /// <summary>Version of the independently approved plan.</summary>
    public string Schema => "circuitweave.clocked-pair-plan/v1";
}

/// <summary>Raw simulator observations have no publication or qualification authority.</summary>
public sealed record ClockedParityResult(ClockedParityPlan Plan, ExternalSimulationObservation Native,
    ExternalSimulationObservation Circt, int MatchedEdges)
{
    /// <summary>Scope of the observed sample comparison.</summary>
    public string Status => "CandidateOnly";
}

internal static class ClockedParityExecution
{
    internal static (ExternalSimulationRequest Native, ExternalSimulationRequest Circt) Requests(
        ClockedParityPlan plan, ExternalSimulationScenario scenario, string directory,
        ExternalSimulationToolPin iverilog, ExternalSimulationToolPin vvp)
    {
        ExternalSimulationRequest Request(string file, string rtlSha256) =>
            new(rtlSha256, plan.PlanSha256, plan.ModuleName, plan.ClockSha256, [])
            {
                SourcePath = directory + "/expectations.json", SourceSha256 = plan.ExpectedSha256,
                RtlPath = directory + "/" + file, WorkingDirectory = directory,
                Scenario = scenario, Iverilog = iverilog, Vvp = vvp
            };
        return (Request("native.sv", plan.NativeRtlSha256), Request("circt.sv", plan.CirctRtlSha256));
    }

    internal static ClockedParityPlan Prepare(ClockedParityCommand.Inputs pair, string exportPin, string expectedPin)
        => Bind(pair, exportPin, expectedPin).Plan;

    internal static (ClockedParityPlan Plan, ExternalSimulationScenario Scenario) Bind(
        ClockedParityCommand.Inputs pair, string exportPin, string expectedPin)
    {
        static bool InvalidIdentifier(string name) =>
            name.Length == 0 || !char.IsAsciiLetter(name[0]) && name[0] != '_' ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_');

        if (InvalidIdentifier(pair.Module.Name) || pair.Clock != "clk" || pair.Outputs.Sum(q => q.Width) > 256 ||
            pair.Module.Name is "cw_ext03_tb" or { Length: > 128 } ||
            pair.Module.Ports.Any(p => InvalidIdentifier(p.Name) || p.Name is "cw_ext03_tb" or "dut" or { Length: > 64 }))
            throw new InvalidDataException("FG14-CLOCKED-PLAN: EXT03 requires clk, bounded non-reserved names and at most 256 output bits.");

        var edges = ClockedParityEdges.Validate(pair.Edges, pair.Clock, pair.Reset, pair.InputWidths, pair.Outputs);
        var ports = pair.Module.Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
            p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output))
            .ToArray();
        static Dictionary<string, string> Hex(Dictionary<string, string> bits) =>
            bits.ToDictionary(p => p.Key, p => Convert.ToUInt64(p.Value, 2).ToString(
                "x" + ((p.Value.Length + 3) / 4).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
                StringComparer.Ordinal);

        // The falling sample drives the next inputs but still sees the previous Q.
        var samples = new List<ExternalSimulationVector>(2 * edges.Count - 1);
        Dictionary<string, string>? previous = null;
        foreach (var edge in edges)
        {
            var inputs = Hex(edge.Inputs);
            if (previous is not null)
                samples.Add(new(new Dictionary<string, string>(inputs) { [pair.Clock] = "0" }, previous));
            inputs.Add(pair.Clock, "1");
            var outputs = Hex(edge.Outputs);
            samples.Add(new(inputs, outputs));
            previous = outputs;
        }
        var contract = new ExternalClockedPairContract(pair.Clock, pair.Reset);
        var scenario = new ExternalSimulationScenario(ports, samples, true,
            ExternalSimulationDigests.ClockedPairContractText(contract)) { ClockedPair = contract };
        var plan = new ClockedParityPlan(pair.Invocation, pair.Module.Name, exportPin, expectedPin,
            pair.Export.GetProperty("rtlSha256").GetString()!, pair.Export.GetProperty("systemVerilogSha256").GetString()!,
            ExternalSimulationDigests.PlanSha256(scenario), ExternalSimulationDigests.ClockSha256(scenario),
            edges.Count, samples.Count);
        return (plan, scenario);
    }
}

/// <summary>Host entry point for approved paired clocked execution.</summary>
public sealed partial class CSharpHlsCompileService
{
    /// <summary>
    /// Seal both observations for cold import after checking the exact published input bytes and
    /// the independently approved host profile. The host retains the returned bytes and pins them externally.
    /// </summary>
    public static byte[] EncodeClockedParityReceipt(ClockedParityResult result, string exportPath,
        string expectationsPath, string hostProfilePath, string hostProfileSha256, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        var host = ClockedParityReceipt.ReadProfile(CpuWindowInspectCommand.ReadPinnedJson(hostProfilePath,
            hostProfileSha256, ClockedParityReceipt.HostProfileBytes, token));
        var approved = host.Approved;
        var export = CpuWindowInspectCommand.ReadPinnedJson(exportPath, approved.ExportSha256, 8 * 1024 * 1024, token);
        var expected = CpuWindowInspectCommand.ReadPinnedJson(expectationsPath, approved.ExpectedSha256, 8 * 1024 * 1024, token);
        var inputs = ClockedParityCommand.Open(export, approved.ExportSha256, expected);
        token.ThrowIfCancellationRequested();
        byte[] bytes = ClockedParityReceipt.Seal(result, host, hostProfileSha256, inputs);
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    /// <summary>Execute only through the caller's approved isolated Linux bridge and independently pinned plan.</summary>
    public static async Task<ClockedParityResult> CompareClockedParityAsync(
        string exportPath, string expectationsPath, ClockedParityPlan approved,
        string workspace, IHardwareToolBridge approvedBridge, ExternalSimulationToolPin iverilog,
        ExternalSimulationToolPin vvp, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(approvedBridge);
        if (iverilog is not { ToolId: "iverilog" } || vvp is not { ToolId: "vvp" } ||
            !ExternalSimulationDigests.IsSha256(iverilog.BinarySha256) ||
            !ExternalSimulationDigests.IsSha256(vvp.BinarySha256) ||
            !ExternalSimulationDigests.IsSha256(iverilog.VersionTranscriptSha256) ||
            !ExternalSimulationDigests.IsSha256(vvp.VersionTranscriptSha256) ||
            string.IsNullOrWhiteSpace(iverilog.ExactVersion) || string.IsNullOrWhiteSpace(vvp.ExactVersion))
            throw new InvalidDataException("FG14-CLOCKED-TOOLS: Both approved tool identities are required.");

        byte[] exportBytes = CpuWindowInspectCommand.ReadPinnedJson(exportPath, approved.ExportSha256, 8 * 1024 * 1024, token);
        byte[] expectations = CpuWindowInspectCommand.ReadPinnedJson(expectationsPath, approved.ExpectedSha256, 8 * 1024 * 1024, token);
        var pair = ClockedParityCommand.Open(exportBytes, approved.ExportSha256, expectations);
        var (plan, scenario) = ClockedParityExecution.Bind(pair, approved.ExportSha256, approved.ExpectedSha256);
        if (plan != approved)
            throw new InvalidDataException("FG14-CLOCKED-PLAN: Reopened pair differs from the approved plan.");

        token.ThrowIfCancellationRequested();
        var staged = ClockedParityWorkspace.Stage(workspace, expectations,
            pair.Export.GetProperty("nativeRtlBytes").GetBytesFromBase64(),
            pair.Export.GetProperty("circtRtlBytes").GetBytesFromBase64());
        var (nativeRequest, circtRequest) = ClockedParityExecution.Requests(plan, scenario,
            Path.GetDirectoryName(staged.SourcePath)!, iverilog, vvp);
        var pins = new Dictionary<string, string>
        {
            ["iverilog"] = iverilog.BinarySha256,
            ["vvp"] = vvp.BinarySha256
        };
        var provider = new IcarusVectorSimulationProvider(new ToolBridgeSimulationTransport(approvedBridge, pins));
        var native = await provider.SimulateAsync(nativeRequest, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (native.Status == ExternalSimulationStatus.Blocked)
            throw new InvalidDataException("FG14-CLOCKED-NATIVE: " + native.DiagnosticCode + " " + native.FailureReason);
        var circt = await provider.SimulateAsync(circtRequest, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        int matched = ClockedParityObservation.Compare(nativeRequest, native, circtRequest, circt);
        if (matched != plan.EdgeCount)
            throw new InvalidDataException("FG14-CLOCKED-PAIR: Incomplete post-rising observations.");
        return new(plan, native, circt, matched);
    }
}
