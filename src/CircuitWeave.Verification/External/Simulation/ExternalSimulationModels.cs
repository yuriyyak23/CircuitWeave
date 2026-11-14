// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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
    string ClockContractText);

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
    string ToolId, IReadOnlyList<string> Arguments, string WorkingDirectory, TimeSpan Timeout);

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
    public static string Sha256(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static string Text(string value) => Sha256(Encoding.UTF8.GetBytes(value));

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

    /// <summary>Canonical contract material: sorted port maps; order of vectors is significant.</summary>
    public static string Plan(ExternalSimulationScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var material = new
        {
            schema = "cw-ext03/plan-v1",
            clocked = scenario.Clocked,
            ports = scenario.Ports.Select(p => new { p.Name, p.Width, direction = p.Direction.ToString() })
                .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray(),
            vectors = scenario.Vectors.Select(v => new
            {
                inputs = v.Inputs.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray(),
                outputs = v.ExpectedOutputs.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray()
            }).ToArray()
        };
        return JsonSerializer.Serialize(material);
    }

    public static string PlanSha256(ExternalSimulationScenario scenario) => Text(Plan(scenario));
    public static string ClockSha256(ExternalSimulationScenario scenario) =>
        Text("cw-ext03/clock-v1\n" + (scenario.Clocked ? "clocked" : "combinational") +
             "\n" + scenario.ClockContractText);
}
