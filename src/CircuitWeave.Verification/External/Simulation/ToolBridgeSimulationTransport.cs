using CircuitWeave.ToolBridge;

namespace CircuitWeave.Verification.External.Simulation;

/// <summary>
/// Concrete EXT03 Icarus/VVP transport through the ONE existing ToolBridge.
/// The Icarus provider independently checks version transcripts, compiler output,
/// exact vector traces, RTL/harness hashes and clock scope. This transport reports
/// bytes/exit, never independent equivalence. The caller must supply a CW-INT-14
/// qualified isolated host; an unqualified bridge is not a production permit.
/// </summary>
public sealed class ToolBridgeSimulationTransport(
    IHardwareToolBridge bridge,
    IReadOnlyDictionary<string, string> binaryPins) : IExternalSimulationTransport
{
    public async Task<ExternalSimulationToolResult> ExecuteAsync(
        ExternalSimulationToolCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ct.ThrowIfCancellationRequested();
        if (bridge is null || binaryPins is null ||
            command.ToolId is not ("iverilog" or "vvp") ||
            !binaryPins.TryGetValue(command.ToolId, out string? expectedSha) ||
            !ExternalSimulationDigests.IsSha256(expectedSha) ||
            command.Arguments is null || command.Arguments.Count is > 128 ||
            command.Arguments.Any(a => a is null || a.Length > 8192) ||
            (command.MaxCapturedCharacters != 262_144 &&
                (command.ToolId != "vvp" || command.MaxCapturedCharacters != 2_097_152)) ||
            command.Timeout < TimeSpan.FromMilliseconds(100) ||
            command.Timeout > TimeSpan.FromMinutes(5))
            throw new InvalidOperationException("CW-INT-11: incomplete approved Icarus/VVP transport contract.");

        ToolInvocationResult result = await bridge.InvokeAsync(
            new ToolInvocation(command.ToolId, command.Arguments.ToArray(),
                command.WorkingDirectory, command.Timeout, command.MaxCapturedCharacters), ct)
            .ConfigureAwait(false);
        if (result is null || result.Audit is null ||
            result.ToolId != command.ToolId || result.ExecutableSha256 != expectedSha ||
            result.StandardOutput is null || result.StandardError is null ||
            result.Audit.ToolId != command.ToolId ||
            result.Audit.ExecutableSha256 != expectedSha ||
            result.Audit.ExitCode != result.ExitCode ||
            result.Audit.OutputTruncated != result.OutputTruncated ||
            !ExternalSimulationDigests.IsSha256(result.Audit.InputSha256) ||
            result.Audit.StdoutSha256 != ExternalSimulationDigests.Text(result.StandardOutput) ||
            result.Audit.StderrSha256 != ExternalSimulationDigests.Text(result.StandardError) ||
            result.Audit.DiagnosticCode != (result.OutputTruncated
                ? ToolBridgeDiagnosticCodes.OutputLimit
                : result.ExitCode == 0
                    ? ToolBridgeDiagnosticCodes.Success
                    : ToolBridgeDiagnosticCodes.NonzeroExit))
            throw new InvalidOperationException("CW-INT-11: missing or altered ToolBridge audit.");

        return new ExternalSimulationToolResult(result.ToolId,
            result.ExecutableSha256, result.ExitCode, result.StandardOutput,
            result.StandardError, result.OutputTruncated, result.Audit.DeterministicDigest);
    }
}
