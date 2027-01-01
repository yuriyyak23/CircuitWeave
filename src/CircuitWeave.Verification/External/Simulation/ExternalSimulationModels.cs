// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Verification.External.Simulation;

public enum ExternalSimulationStatus { Blocked, Mismatched, Matched }
public enum ExternalSimulationDirection { Input, Output }

public sealed record ExternalSimulationPort(string Name, int Width, ExternalSimulationDirection Direction);
public sealed record ExternalSimulationVector(
    IReadOnlyDictionary<string, string> Inputs,
    IReadOnlyDictionary<string, string> ExpectedOutputs);

/// <summary>
/// Explicit flat-bitvector Icarus scenario. Clocked vectors drive the full input set,
/// including clock/reset, in chronological order at one-nanosecond sample intervals.
/// </summary>
public sealed record ExternalSimulationScenario(
    IReadOnlyList<ExternalSimulationPort> Ports,
    IReadOnlyList<ExternalSimulationVector> Vectors,
    bool Clocked,
    string ClockContractText)
{
    /// <summary>Explicit opt-in for paired clocked SV with multiple registered outputs.</summary>
    public ExternalClockedPairContract? ClockedPair { get; init; }
}

/// <summary>EXT03 rising clock and synchronous active-high reset port identities.</summary>
public sealed record ExternalClockedPairContract(string ClockPort, string ResetPort)
{
    /// <summary>Allow combinational low-phase observations after changing handshake inputs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PreEdgeHandshake { get; init; }
}

/// <summary>Logical IDs must be iverilog and vvp. Version transcript is independently pinned.</summary>
public sealed record ExternalSimulationToolPin(
    string ToolId, string BinarySha256, string ExactVersion, string VersionTranscriptSha256);

/// <summary>
/// Caller-implemented bridge to the existing IHardwareToolBridge. No shell/PATH/child
/// executor is provided by the verification assembly.
/// </summary>
public interface IExternalSimulationTransport
{
    Task<ExternalSimulationToolResult> ExecuteAsync(
        ExternalSimulationToolCommand command, CancellationToken cancellationToken);
}

public sealed record ExternalSimulationToolCommand(
    string ToolId, IReadOnlyList<string> Arguments, string WorkingDirectory, TimeSpan Timeout)
{
    /// <summary>Exact transport budget. An approved external tool profile must authorize it.</summary>
    public int MaxCapturedCharacters { get; init; } = 262_144;
}

public sealed record ExternalSimulationToolResult(
    string ToolId, string ExecutableSha256, int ExitCode, string StandardOutput,
    string StandardError, bool Truncated, string InvocationSha256);

public sealed record ExternalSimulationStepObservation(
    string Stage, string ToolId, string BinarySha256, string ExactVersion,
    string VersionTranscriptSha256, string ArgumentsSha256,    IReadOnlyList<string> Arguments, string WorkingDirectory,
    string StdoutSha256, string StderrSha256, string StandardOutput, string StandardError,
    int ExitCode, bool Truncated, string InvocationSha256);

public sealed record ExternalSimulationSample(int Index, string ActualHex, string ExpectedHex);

public static class ExternalSimulationDigests
{
    /// <summary>Timing identity for a pair of synchronous RTL candidates.</summary>
    public static string ClockedPairContractText(ExternalClockedPairContract contract) =>
        $"posedge-{contract.ClockPort};active-high-synchronous-reset={contract.ResetPort};sample=1ns;" +
        (contract.PreEdgeHandshake ? "cw-clocked-handshake/v1" : "cw-clocked-pair/v1");

    public const string CpuWindowClockContract =
        "posedge-clk;active-high-synchronous-reset=reset;sample=1ns;cw-cpu-window/v1";

    /// <summary>Exact public bus and architectural state of the scheduled CPU window.</summary>
    public static IReadOnlyList<ExternalSimulationPort> CpuWindowPorts { get; } =
        Array.AsReadOnly(new ExternalSimulationPort[]
        {
            new("clk", 1, ExternalSimulationDirection.Input),
            new("reset", 1, ExternalSimulationDirection.Input),
            new("enable", 1, ExternalSimulationDirection.Input),
            new("start", 1, ExternalSimulationDirection.Input),
            new("response_valid", 1, ExternalSimulationDirection.Input),
            new("read_data", 8, ExternalSimulationDirection.Input),
            new("request", 1, ExternalSimulationDirection.Output),
            new("write", 1, ExternalSimulationDirection.Output),
            new("retired", 1, ExternalSimulationDirection.Output),
            new("fault", 1, ExternalSimulationDirection.Output),
            new("address", 16, ExternalSimulationDirection.Output),
            new("write_data", 8, ExternalSimulationDirection.Output),
            new("pc", 16, ExternalSimulationDirection.Output),
            new("phase", 8, ExternalSimulationDirection.Output),
            new("low", 8, ExternalSimulationDirection.Output),
            new("high", 8, ExternalSimulationDirection.Output),
            new("cycles", 8, ExternalSimulationDirection.Output),
            new("next_pc", 16, ExternalSimulationDirection.Output),
            new("opcode", 8, ExternalSimulationDirection.Output),
            new("ordinal", 8, ExternalSimulationDirection.Output),
            new("gap", 8, ExternalSimulationDirection.Output)
        });

    /// <summary>Exact CPU bus with the architectural and pending CMA accumulator outputs.</summary>
    public static IReadOnlyList<ExternalSimulationPort> CpuWindowMixedPorts { get; } =
        Array.AsReadOnly(CpuWindowPorts.Concat(new ExternalSimulationPort[]
        {
            new("accumulator", 8, ExternalSimulationDirection.Output),
            new("next_accumulator", 8, ExternalSimulationDirection.Output)
        }).ToArray());

    public static string Sha256(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static string Text(string value) => Sha256(Encoding.UTF8.GetBytes(value));

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

    /// <summary>Canonical concatenation of flat outputs in ordinal port name order.</summary>
    public static string PackOutputs(IReadOnlyList<ExternalSimulationPort> ports,
        IReadOnlyDictionary<string, string> outputs)
    {
        var ordered = ports.Where(p => p.Direction == ExternalSimulationDirection.Output)
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        int width = ordered.Sum(p => p.Width);
        if (width is < 1 or > 256 || outputs.Count != ordered.Length ||
            ordered.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ordered.Length)
            throw new InvalidDataException("Invalid aggregate output shape.");
        BigInteger aggregate = BigInteger.Zero;
        foreach (var port in ordered)
        {
            if (port.Width is < 1 or > 64 || !outputs.TryGetValue(port.Name, out var hex) || hex is null ||
                hex.Length != (port.Width + 3) / 4 ||
                !hex.All(char.IsAsciiHexDigitLower) ||
                !ulong.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong value) ||
                (port.Width < 64 && (value >> port.Width) != 0))
                throw new InvalidDataException("Invalid aggregate output value.");
            aggregate = (aggregate << port.Width) | value;
        }
        return aggregate.ToString("x", CultureInfo.InvariantCulture).TrimStart('0')
            .PadLeft((width + 3) / 4, '0');
    }

    /// <summary>Canonical contract material: sorted port maps; order of vectors is significant.</summary>
    public static string Plan(ExternalSimulationScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var ports = scenario.Ports.Select(p => new { p.Name, p.Width, direction = p.Direction.ToString() })
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        var vectors = scenario.Vectors.Select(v => new
        {
            inputs = v.Inputs.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray(),
            outputs = v.ExpectedOutputs.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray()
        }).ToArray();
        if (scenario.ClockedPair is { } pair)
            return JsonSerializer.Serialize(new
            {
                schema = pair.PreEdgeHandshake ? "cw-ext03/clocked-handshake-plan-v1" : "cw-ext03/clocked-pair-plan-v1",
                pair.ClockPort, pair.ResetPort, clocked = scenario.Clocked, ports, vectors
            });
        var material = new
        {
            schema = "cw-ext03/plan-v1",
            clocked = scenario.Clocked,
            ports, vectors
        };
        return JsonSerializer.Serialize(material);
    }

    public static string PlanSha256(ExternalSimulationScenario scenario) => Text(Plan(scenario));
    public static string ClockSha256(ExternalSimulationScenario scenario) =>
        Text("cw-ext03/clock-v1\n" + (scenario.Clocked ? "clocked" : "combinational") +
             "\n" + scenario.ClockContractText);
}
