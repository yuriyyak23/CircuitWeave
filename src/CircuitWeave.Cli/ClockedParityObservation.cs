using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Checks two independently executed clocked traces against the pinned vector plan.</summary>
internal static class ClockedParityObservation
{
    private static readonly Regex Row = new(@"\ACWEXT03\|([0-9]+)\|([0-9a-fA-F]+)\z",
        RegexOptions.CultureInvariant);

    internal static int Compare(ExternalSimulationRequest nativeRequest, ExternalSimulationObservation native,
        ExternalSimulationRequest circtRequest, ExternalSimulationObservation circt)
    {
        Require(nativeRequest?.Scenario is { Clocked: true, ClockedPair: not null } &&
            circtRequest?.Scenario is { Clocked: true, ClockedPair: not null } && native is not null && circt is not null,
            "Missing clocked pair.");
        RequireCollections(native);
        RequireCollections(circt);
        var scenario = nativeRequest!.Scenario!;
        var pair = scenario.ClockedPair!;
        string plan = ExternalSimulationDigests.PlanSha256(scenario);
        string clock = ExternalSimulationDigests.ClockSha256(scenario);
        Require(pair.ClockPort != pair.ResetPort && scenario.ClockContractText ==
            ExternalSimulationDigests.ClockedPairContractText(pair) &&
            plan == ExternalSimulationDigests.PlanSha256(circtRequest!.Scenario!) &&
            clock == ExternalSimulationDigests.ClockSha256(circtRequest.Scenario!) &&
            nativeRequest.TestPlanDigest == plan && circtRequest.TestPlanDigest == plan &&
            nativeRequest.TimingContractDigest == clock && circtRequest.TimingContractDigest == clock &&
            nativeRequest.TopModule == circtRequest.TopModule &&
            nativeRequest.SourceSha256 == circtRequest.SourceSha256 &&
            nativeRequest.SourcePath == circtRequest.SourcePath &&
            nativeRequest.WorkingDirectory == circtRequest.WorkingDirectory &&
            Equals(nativeRequest.Iverilog, circtRequest.Iverilog) && Equals(nativeRequest.Vvp, circtRequest.Vvp) &&
            nativeRequest.RequestedWaveformFormats.Count == 0 && circtRequest.RequestedWaveformFormats.Count == 0 &&
            ExternalSimulationDigests.IsSha256(nativeRequest.SourceSha256) &&
            ExternalSimulationDigests.IsSha256(nativeRequest.RtlSetDigest) &&
            ExternalSimulationDigests.IsSha256(circtRequest.RtlSetDigest) &&
            nativeRequest.RtlPath != circtRequest.RtlPath, "Pair request identities differ.");
        Require(scenario.Vectors.Count is >= 9 and <= 8191 && scenario.Vectors.Count % 2 == 1,
            "Expected initial reset rising edge followed by low/high pairs.");
        Require(scenario.Vectors[0].Inputs[pair.ClockPort] == "1" &&
            scenario.Vectors[0].Inputs[pair.ResetPort] == "1", "First sample must be a reset rising edge.");
        for (int i = 1; i < scenario.Vectors.Count; i += 2)
        {
            var low = scenario.Vectors[i];
            var high = scenario.Vectors[i + 1];
            Require(low.Inputs[pair.ClockPort] == "0" && high.Inputs[pair.ClockPort] == "1" &&
                low.Inputs.Count == high.Inputs.Count &&
                low.Inputs.All(p => p.Key == pair.ClockPort ||
                    high.Inputs.TryGetValue(p.Key, out string? value) && value == p.Value),
                "Low/high stimuli differ.");
            Require(ExternalSimulationDigests.PackOutputs(scenario.Ports, low.ExpectedOutputs) ==
                ExternalSimulationDigests.PackOutputs(scenario.Ports, scenario.Vectors[i - 1].ExpectedOutputs),
                "Independent low sample changes synchronous state.");
        }

        CheckObservation(nativeRequest, native!, scenario, plan, clock);
        CheckObservation(circtRequest, circt!, scenario, plan, clock);
        Require(native!.ArtifactDirectory != circt!.ArtifactDirectory &&
            native.ToolInvocationSha256 != circt.ToolInvocationSha256 &&
            native.HarnessSha256 == circt.HarnessSha256 &&
            native.CocotbDriverSha256 == circt.CocotbDriverSha256,
            "Pair must use separate runs of the same harness.");
        var invocationIds = native.Steps.Concat(circt.Steps).Select(s => s.InvocationSha256).ToArray();
        Require(invocationIds.Distinct(StringComparer.Ordinal).Count() == invocationIds.Length,
            "Tool invocation reused across runs.");
        return (scenario.Vectors.Count + 1) / 2;
    }

    private static void RequireCollections(ExternalSimulationObservation observation)
    {
        Require(observation.Steps is { Count: 4 } && observation.Samples is not null &&
            observation.Steps.All(s => s is not null && s.Arguments is not null &&
                s.Arguments.All(a => a is not null) && s.StandardOutput is not null && s.StandardError is not null) &&
            observation.Samples.All(s => s is not null && s.ActualHex is not null && s.ExpectedHex is not null),
            "Missing tool steps, arguments or samples.");
    }

    /// <summary>Cold-check one externally supplied observation without executing tools.</summary>
    internal static int ReplaySingle(ExternalSimulationRequest request, ExternalSimulationObservation observation,
        string iverilogPath, string vvpPath)
    {
        Require(request?.Scenario is { Clocked: true, ClockedPair: not null } && observation is not null,
            "Missing clocked observation.");
        RequireCollections(observation!);
        var scenario = request!.Scenario!;
        var pair = scenario.ClockedPair!;
        string plan = ExternalSimulationDigests.PlanSha256(scenario);
        string clock = ExternalSimulationDigests.ClockSha256(scenario);
        Require(pair.ClockPort != pair.ResetPort && scenario.ClockContractText ==
            ExternalSimulationDigests.ClockedPairContractText(pair) && request.TestPlanDigest == plan &&
            request.TimingContractDigest == clock && ExternalSimulationDigests.IsSha256(request.SourceSha256) &&
            ExternalSimulationDigests.IsSha256(request.RtlSetDigest) && request.RequestedWaveformFormats is [] or ["vcd"] &&
            CanonicalLinuxPath(request.SourcePath) && CanonicalLinuxPath(request.RtlPath) &&
            request.SourcePath != request.RtlPath && CanonicalLinuxPath(request.WorkingDirectory) &&
            CanonicalLinuxPath(iverilogPath) && CanonicalLinuxPath(vvpPath) && iverilogPath != vvpPath,
            "Single request identities differ.");
        // The provider validates port coverage, widths, clock alternation and held low samples.
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(request.TopModule, scenario,
            request.RequestedWaveformFormats is ["vcd"]);
        Require(observation!.HarnessSha256 == artifacts.HarnessSha256 &&
            observation.CocotbDriverSha256 == artifacts.DriverSha256, "Generated artifact digest differs.");
        CheckObservation(request, observation, scenario, plan, clock);
        CheckInvocations(observation, iverilogPath, vvpPath);
        Require(observation.Steps.Select(s => s.InvocationSha256).Distinct(StringComparer.Ordinal).Count() ==
            observation.Steps.Count, "Tool invocation reused within run.");
        return (scenario.Vectors.Count + 1) / 2;
    }

    /// <summary>Replays the approved ToolBridge audit and generated artifact digests after comparison.</summary>
    internal static void CheckReceipt(ExternalSimulationObservation native, ExternalSimulationObservation circt,
        string iverilogPath, string vvpPath, string moduleName, ExternalSimulationScenario scenario)
    {
        var artifacts = IcarusVectorSimulationProvider.ClockedPairArtifactDigests(moduleName, scenario);
        // Compare already required the same inert inputs and a full step list on both sides.
        Require(native.HarnessSha256 == artifacts.HarnessSha256 &&
            native.CocotbDriverSha256 == artifacts.DriverSha256, "Generated artifact digest differs.");
        CheckInvocations(native, iverilogPath, vvpPath);
        CheckInvocations(circt, iverilogPath, vvpPath);
    }

    private static void CheckInvocations(ExternalSimulationObservation observation, string iverilogPath, string vvpPath)
    {
        for (int i = 0; i < observation.Steps.Count; i++)
        {
            var step = observation.Steps[i];
            string executable = i is 0 or 2 ? iverilogPath : vvpPath;
            var invocation = new ToolInvocation(step.ToolId, step.Arguments, step.WorkingDirectory,
                IcarusVectorSimulationProvider.DefaultCommandTimeout, i == 3
                    ? IcarusVectorSimulationProvider.RuntimeOutputLimit : IcarusVectorSimulationProvider.StandardOutputLimit);
            string digest = ToolAuditReplay.SuccessDigest(invocation, executable, step.BinarySha256,
                step.StdoutSha256, step.StderrSha256);
            Require(step.InvocationSha256 == digest, $"Tool invocation receipt differs at step {i}.");
        }
    }

    private static void CheckObservation(ExternalSimulationRequest request, ExternalSimulationObservation observation,
        ExternalSimulationScenario scenario, string plan, string clock)
    {
        if (observation.Status == ExternalSimulationStatus.Blocked)
            throw new InvalidDataException($"FG14-CLOCKED-OBSERVATION: {request.RtlPath} {observation.DiagnosticCode} {observation.FailureReason}");
        // Identify the first differing Q from a complete, well-formed mismatch trace.
        if (observation.Status == ExternalSimulationStatus.Mismatched &&
            observation.Samples.Count == scenario.Vectors.Count)
        {
            for (int i = 0; i < scenario.Vectors.Count; i++)
                CheckOutput(observation.Samples[i].ActualHex, scenario, i);
        }
        Require(observation.Status == ExternalSimulationStatus.Matched && observation.ExitCode == 0 &&
            !observation.Truncated && observation.DiagnosticCode == "CWEXT03-VECTORS-MATCHED" &&
            observation.FailureReason is null &&
            (request.RequestedWaveformFormats is ["vcd"]
                ? ExternalSimulationDigests.IsSha256(observation.WaveformSha256) : observation.WaveformSha256 is null) &&
            observation.CoverageSha256 is null &&
            observation.SourceSha256 == request.SourceSha256 && observation.RtlSha256 == request.RtlSetDigest &&
            observation.VectorSha256 == plan && observation.ClockSha256 == clock &&
            ExternalSimulationDigests.IsSha256(observation.BytecodeSha256) &&
            ExternalSimulationDigests.IsSha256(observation.HarnessSha256) &&
            ExternalSimulationDigests.IsSha256(observation.CocotbDriverSha256),
            "Observation status or identity differs.");
        string directory = observation.ArtifactDirectory ?? "";
        Require(CanonicalLinuxPath(request.WorkingDirectory) && CanonicalLinuxPath(directory),
            "Invalid run directory.");
        int slash = directory.LastIndexOf('/');
        string parent = slash == 0 ? "/" : directory[..slash];
        string leaf = directory[(slash + 1)..];
        Require(parent == request.WorkingDirectory && leaf.StartsWith("cw-ext03-", StringComparison.Ordinal) &&
            leaf.Length == 41 && Guid.TryParseExact(leaf[9..], "N", out Guid id) &&
            id.ToString("N") == leaf[9..], "Run directory is not a direct child.");
        string[] stages = ["iverilog-version", "vvp-version", "iverilog-compile", "vvp-execute"];
        string rtl = directory + "/candidate.sv";
        string tb = directory + "/cw_ext03_tb.sv";
        string binary = directory + "/simulation.vvp";
        string[][] argv = [["-V"], ["-V"], ["-g2012", "-s", "cw_ext03_tb", "-o", binary, rtl, tb], ["-n", binary]];
        ExternalSimulationToolPin?[] pins = [request.Iverilog, request.Vvp, request.Iverilog, request.Vvp];
        Require(observation.Steps.Count == 4 && observation.Samples.Count == scenario.Vectors.Count, "Incomplete trace.");
        for (int i = 0; i < 4; i++)
        {
            var step = observation.Steps[i];
            var pin = pins[i];
            string tool = i is 0 or 2 ? "iverilog" : "vvp";
            Require(step is not null && pin is not null && pin.ToolId == tool &&
                ExternalSimulationDigests.IsSha256(pin.BinarySha256) &&
                ExternalSimulationDigests.IsSha256(pin.VersionTranscriptSha256) &&
                !string.IsNullOrWhiteSpace(pin.ExactVersion) &&
                step.Stage == stages[i] && step.ToolId == tool && step.BinarySha256 == pin.BinarySha256 &&
                step.ExactVersion == pin.ExactVersion && step.VersionTranscriptSha256 == pin.VersionTranscriptSha256 &&
                step.WorkingDirectory == directory && step.Arguments.SequenceEqual(argv[i]) &&
                step.ArgumentsSha256 == ExternalSimulationDigests.Text(JsonSerializer.Serialize(argv[i])) &&
                step.ExitCode == 0 && !step.Truncated && ExternalSimulationDigests.IsSha256(step.InvocationSha256) &&
                step.StandardOutput is not null && step.StandardError is not null &&
                step.StandardOutput.Length <= (i == 3 ? IcarusVectorSimulationProvider.RuntimeOutputLimit :
                    IcarusVectorSimulationProvider.StandardOutputLimit) &&
                step.StandardError.Length <= IcarusVectorSimulationProvider.StandardOutputLimit &&
                step.StdoutSha256 == ExternalSimulationDigests.Text(step.StandardOutput) &&
                step.StderrSha256 == ExternalSimulationDigests.Text(step.StandardError), "Invalid tool step.");
            if (i < 2)
                Require(pin!.VersionTranscriptSha256 == ExternalSimulationDigests.Text(step.StandardOutput + "\n" + step.StandardError) &&
                    (step.StandardOutput + "\n" + step.StandardError).Contains(pin.ExactVersion, StringComparison.Ordinal),
                    "Version transcript differs.");
            if (i == 2) Require(step.StandardOutput.Length == 0 && step.StandardError.Length == 0, "Compiler diagnostics.");
            if (i == 3) Require(step.StandardError.Length == 0 && observation.TestReportSha256 == step.StdoutSha256,
                "Runtime report differs.");
        }
        string transcript = JsonSerializer.Serialize(observation.Steps.Select(s => new
        {
            s.Stage, s.ToolId, s.BinarySha256, s.ExactVersion, s.VersionTranscriptSha256,
            s.ArgumentsSha256, s.WorkingDirectory, s.StdoutSha256, s.StderrSha256,
            s.ExitCode, s.Truncated, s.InvocationSha256
        }));
        Require(observation.ToolInvocationSha256 == ExternalSimulationDigests.Text(transcript), "Tool transcript differs.");
        string[] lines = observation.Steps[3].StandardOutput.Split('\n');
        if (lines.Length > 0 && lines[^1] == "") lines = lines[..^1];
        if (request.RequestedWaveformFormats is ["vcd"] && lines.Length > 0 &&
            lines[0].TrimEnd('\r') == "VCD info: dumpfile trace.vcd opened for output.")
            lines = lines[1..];
        Require(lines.Length == scenario.Vectors.Count, "Trace row count differs.");

        for (int i = 0; i < lines.Length; i++)
        {
            Match match = Row.Match(lines[i].TrimEnd('\r'));
            Require(match.Success && match.Groups[1].Value == i.ToString(CultureInfo.InvariantCulture), "Malformed trace row.");
            string actual = match.Groups[2].Value.ToLowerInvariant();
            string expected = ExternalSimulationDigests.PackOutputs(scenario.Ports, scenario.Vectors[i].ExpectedOutputs);
            var sample = observation.Samples[i];
            CheckOutput(actual, scenario, i);
            Require(sample is not null && sample.Index == i && sample.ActualHex == actual &&
                sample.ExpectedHex == expected && actual == expected, "Trace differs from independent expectation.");
        }
    }

    private static void CheckOutput(string actual, ExternalSimulationScenario scenario, int sampleIndex)
    {
        int width = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output).Sum(p => p.Width);
        Require(actual is not null && actual.Length == (width + 3) / 4 &&
            actual.All(char.IsAsciiHexDigitLower), "Malformed aggregate output.");
        BigInteger packed = BigInteger.Parse("0" + actual, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        Require((packed >> width).IsZero, "Aggregate exceeds output width.");
        var outputs = scenario.Ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        for (int i = outputs.Length - 1; i >= 0; i--)
        {
            var port = outputs[i];
            ulong mask = port.Width == 64 ? ulong.MaxValue : (1UL << port.Width) - 1;
            ulong value = (ulong)(packed & mask);
            string expected = scenario.Vectors[sampleIndex].ExpectedOutputs[port.Name];
            string observed = value.ToString("x", CultureInfo.InvariantCulture).PadLeft((port.Width + 3) / 4, '0');
            Require(observed == expected, $"Sample {sampleIndex}, output {port.Name}: expected {expected}, observed {observed}.");
            packed >>= port.Width;
        }
    }

    internal static bool CanonicalLinuxPath(string path) => path is { Length: > 0 and <= 4096 } && path[0] == '/' &&
        !path.Contains('\\') && !path.Any(char.IsControl) &&
        (path == "/" || path[1..].Split('/').All(part => part.Length > 0 && part is not ("." or "..")));

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("FG14-CLOCKED-OBSERVATION: " + reason);
    }
}
