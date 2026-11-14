using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend;

public sealed record RtlSourceFile(string Path, string Content, string Sha256);
public sealed record HardwareBackendOptions(string BackendId, string ToolchainPath,
    string? TargetFamily, IReadOnlyDictionary<string, string> Environment);
public sealed record HardwareBackendResult(bool Accepted, IReadOnlyList<RtlSourceFile> Files,
    IReadOnlyList<HwDiagnostic> Diagnostics, string? LoweringDigest);
public sealed record HardwareMlirModule(string Text, string ContentDigest);

public interface IHardwareMlirLowerer
{
    HardwareMlirModule LowerToMlir(HwValidatedDesign design, HardwareBackendOptions options,
        CancellationToken cancellationToken = default);
}
public interface IHardwareBackend
{
    string BackendId { get; }
    Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default);
}
public interface IHardwareBackendRegistry
{
    IHardwareBackend Resolve(string backendId);
}
public interface IExternalToolRunner
{
    Task<ToolExecutionResult> RunAsync(string executable, IReadOnlyList<string> arguments,
        string workingDirectory, CancellationToken cancellationToken = default);
}
public sealed record ToolExecutionResult(int ExitCode, string Stdout, string Stderr, string ToolDigest);
