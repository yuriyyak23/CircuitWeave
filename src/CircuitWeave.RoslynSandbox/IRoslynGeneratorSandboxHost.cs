namespace CircuitWeave.RoslynSandbox;

/// <summary>
/// Executes only the frozen Roslyn generator request. Returned output and host receipt remain
/// untrusted until separately validated and authenticated; this is not a generic process API.
/// </summary>
public interface IRoslynGeneratorSandboxHost
{
    Task<RoslynGeneratorSandboxResult> ExecuteAsync(
        RoslynGeneratorSandboxRequest request, CancellationToken cancellationToken = default);
}
