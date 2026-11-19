using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>CIRCT is a versioned interchangeable backend, never the authority for C# semantics.</summary>
public sealed class CirctMlirLowerer : IHardwareMlirLowerer
{
    public HardwareMlirModule LowerToMlir(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default) =>
        new ScalarCirctMlirLowerer().LowerToMlir(design, options, cancellationToken);
}

public sealed class CirctCliBackend : IHardwareBackend
{
    public string BackendId => "circt-cli";

    // CW-INT-08 has a candidate file sealer (CirctCandidateWorkspace), but
    // CW-INT-14 has not supplied qualified native isolation. Neither a
    // candidate blob nor an unisolated ToolBridge invocation can authorize
    // production EmitAsync. Keep the historical SPI refusal until the
    // existing isolation owner is integrated and independently tested.
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new HardwareBackendResult(false, [],
            [new HwDiagnostic("HWC0709", HwDiagnosticSeverity.Error,
                "Candidate-only CIRCT backend cannot emit accepted RTL without independent evidence.")],
            null));
    }
}

/// <summary>Optional future MLIR.NET adapter, requires qualified CIRCT dialect compatibility.</summary>
public sealed class MlirNetExperimentalBackend : IHardwareBackend
{
    public string BackendId => "mlir-net-experimental";
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("No qualified MLIR.NET/CIRCT integration exists.");
}

/// <summary>Optional future CIRCT C API adapter. ABI and ownership must be proven.</summary>
public sealed class CirctNativeExperimentalBackend : IHardwareBackend
{
    public string BackendId => "circt-native-experimental";
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("No qualified CIRCT native binding exists.");
}
