using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend;

public sealed record HardwareSourceRequest(
    IReadOnlyList<string> SourcePaths,
    IReadOnlyList<string> OwnedBodyReferences,
    IReadOnlyList<string> MetadataOnlyReferences,
    IReadOnlyList<string> RootSelectors,
    HwToolchainIdentity Toolchain,
    string? SourceInputsDigest = null);

public sealed record HardwareAdmissionReport(
    HwAdmissionVerdict Verdict, IReadOnlyList<HwDiagnostic> Diagnostics,
    HwSourceSymbolIdentity? Symbol,
    string LanguageProfile, string? TypedBodyDigest = null);

public sealed record HardwareFrontendResult(
    HardwareAdmissionReport Admission,
    HwDesign? CandidateDesign,
    IReadOnlyList<HwSourceOrigin> SourceMaps,
    IReadOnlyList<string>? OwnedBodySourcePaths = null);

public interface IHardwareFrontend
{
    HardwareFrontendResult Extract(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default);
}

public interface IHardwareMemoryFrontend
{
    HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        HwToolchainIdentity toolchain, CancellationToken cancellationToken = default);

    HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages,
        HardwareMemoryAliasing memoryAliasing, HwToolchainIdentity toolchain,
        CancellationToken cancellationToken = default) =>
        additionalImages is null || (additionalImages.Count != 0 &&
            memoryAliasing != HardwareMemoryAliasing.Disjoint)
            ? new(false, null, [new("CW-RAM-FE-001", HwDiagnosticSeverity.Error,
                "This RAM frontend does not support the requested explicit initial-image aliasing.")])
            : ExtractBoundedRam(source, moduleName, semanticId, clockPort, readDataPort,
                initialBytes, toolchain, cancellationToken);
}

/// <summary>A source analysis either resolves a legacy RAM candidate or admits a deferred FSM plan.</summary>
public sealed record HardwareRamAnalysis(HwValidationResult Validation, HardwareRamFsmPlan? Fsm = null);

/// <summary>A reusable lowering capability over one admitted behavioral boundary.</summary>
public sealed class HardwareRamFsmPlan(Func<CancellationToken, HwValidationResult> materialize)
{
    private readonly Func<CancellationToken, HwValidationResult> build =
        materialize ?? throw new ArgumentNullException(nameof(materialize));

    public HwValidationResult Materialize(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return build(cancellationToken);
    }
}

public interface IHardwareRamAnalysisFrontend : IHardwareMemoryFrontend
{
    HardwareRamAnalysis AnalyzeBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages,
        HardwareMemoryAliasing memoryAliasing, HwToolchainIdentity toolchain,
        CancellationToken cancellationToken = default);
}

public enum HardwareMemoryAliasing
{
    Unspecified = 0,
    Disjoint = 1
}

public interface IHardwareSchedulingFrontend
{
    Roslyn.BehavioralScheduleProjectionResult ProjectStraightLineSchedule(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default);
}

public interface IHardwareSourceSemanticAnalyzer
{
    HardwareAdmissionReport Analyze(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default);
}

public interface IHardwareIntrinsicRegistry
{
    bool ContainsExactSemanticId(string semanticId);
}
