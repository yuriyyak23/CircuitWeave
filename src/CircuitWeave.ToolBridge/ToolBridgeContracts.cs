using CircuitWeave.Backend;

namespace CircuitWeave.ToolBridge;

/// <summary>
/// A binary selected by exact logical ID, absolute path and SHA-256.
/// On Linux the bridge additionally requires a root-owned, non-user-writable path chain.
/// </summary>
public sealed record PinnedTool(string Id, string ExecutablePath, string Sha256);

public sealed record ToolInvocation(
    string ToolId,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    TimeSpan Timeout,
    int MaxCapturedCharacters = 262_144,
    IReadOnlyDictionary<string, string>? Environment = null);

public sealed record ToolInvocationResult(
    string ToolId,
    string ExecutableSha256,
    int ExitCode,
    string StandardOutput,
    string StandardError,
    TimeSpan Duration,
    bool OutputTruncated)
{
    public bool Succeeded => ExitCode == 0 && !OutputTruncated;

    /// <summary>Redacted audit metadata; never includes arguments, environment values or output text.</summary>
    public ToolAuditRecord? Audit { get; init; }
}

/// <summary>
/// Per-instance resource and trust policy. Defaults intentionally exclude PATH, HOME, LD_*,
/// DYLD_* and all arbitrary environment variables. This is not a filesystem or process sandbox.
/// </summary>
public sealed record ToolBridgeSecurityOptions
{
    public int MaxConcurrentProcesses { get; init; } = 4;
    public TimeSpan MaximumTimeout { get; init; } = TimeSpan.FromMinutes(5);
    public IReadOnlyCollection<string> AllowedEnvironmentKeys { get; init; } =
        ["LANG", "LC_ALL", "TZ", "SOURCE_DATE_EPOCH"];
    public IReadOnlyCollection<string> ProtectedArtifactRoots { get; init; } = [];
    public Action<ToolAuditRecord>? AuditObserver { get; init; }
}

/// <summary>
/// Outcome-only record; hash fields are lower-case SHA-256. ElapsedMilliseconds is observational,
/// never part of DeterministicDigest. Do not log raw ToolInvocation or ToolInvocationResult streams.
/// </summary>
public sealed record ToolAuditRecord(
    string ToolId,
    string ExecutableSha256,
    string InputSha256,
    string? StdoutSha256,
    string? StderrSha256,
    int? ExitCode,
    string DiagnosticCode,
    bool OutputTruncated,
    long ElapsedMilliseconds)
{
    public string DeterministicDigest => ToolInvocationFingerprint.AuditDigest(this);
}

/// <summary>Starts an external tool as a process; not Task.Run over a synchronous delegate.</summary>
public interface IHardwareToolBridge
{
    Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation,
        CancellationToken cancellationToken = default);
}

/// <summary>Legacy contract adapter for the backend already present in v0.2.</summary>
public sealed class LegacyExternalToolRunnerAdapter(
    IHardwareToolBridge bridge,
    TimeSpan? timeout = null) : IExternalToolRunner
{
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromMinutes(5);

    public async Task<ToolExecutionResult> RunAsync(
        string executable, IReadOnlyList<string> arguments, string workingDirectory,
        CancellationToken cancellationToken = default)
    {
        ToolInvocationResult result = await bridge.InvokeAsync(
            new ToolInvocation(executable, arguments, workingDirectory, _timeout),
            cancellationToken).ConfigureAwait(false);

        if (result.OutputTruncated)
            throw new InvalidOperationException(
                ToolBridgeDiagnosticCodes.OutputLimit + ": tool output exceeded capture limit.");

        return new ToolExecutionResult(result.ExitCode,
            result.StandardOutput, result.StandardError, result.ExecutableSha256);
    }
}

public static class ToolBridgeDiagnosticCodes
{
    public const string Success = "CW-TB-000";
    public const string InvalidRegistration = "CW-TB-001";
    public const string DuplicateId = "CW-TB-002";
    public const string UnknownTool = "CW-TB-003";
    public const string PinMismatch = "CW-TB-010";
    public const string UntrustedExecutable = "CW-TB-020";
    public const string UnsupportedHost = "CW-TB-021";
    public const string MissingExecutable = "CW-TB-022";
    public const string InvalidInvocation = "CW-TB-030";
    public const string EnvironmentDenied = "CW-TB-031";
    public const string ProtectedArtifact = "CW-TB-032";
    public const string StartFailed = "CW-TB-040";
    public const string TimedOut = "CW-TB-050";
    public const string Canceled = "CW-TB-051";
    public const string NonzeroExit = "CW-TB-060";
    public const string OutputLimit = "CW-TB-061";
}

public sealed class ToolBridgeRefusalException(string code, string reason)
    : InvalidOperationException(code + ": " + reason)
{
    public string DiagnosticCode { get; } = code;
}

public sealed class ToolPinMismatchException(string id) :
    InvalidOperationException(ToolBridgeDiagnosticCodes.PinMismatch +
        ": executable hash does not match the trusted tool pin: " + id);

public sealed class UnregisteredToolException(string id) :
    InvalidOperationException(ToolBridgeDiagnosticCodes.UnknownTool +
        ": unregistered hardware tool ID: " + id);
