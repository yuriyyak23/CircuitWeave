using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    internal static HwValidationResult MaterializeStraightMemoryBir(
        BehavioralFunctionBoundary boundary, HardwareMemoryBirRequest request,
        IReadOnlyList<string> orderedInputPorts, HwSourceOrigin origin, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AdditionalImages.Count != 0 || request.MemoryAliasing != HardwareMemoryAliasing.Unspecified ||
            boundary.MemoryTargets is not [var target] ||
            !target.InitialElements.Select(value => checked((byte)value)).ToArray()
                .AsSpan().SequenceEqual(request.InitialBytes.Span))
            return new(false, null, [new("CW-RAM-BIR-002", HwDiagnosticSeverity.Error,
                "Straight RAM BIR does not match the pinned initial image or alias contract.")]);
        return Behavioral.PersistentStraightRamMaterializer.Materialize(boundary, orderedInputPorts,
            request.ModuleName, request.SemanticId, request.ClockPort, request.ReadDataPort,
            request.Toolchain, origin, token);
    }
}
