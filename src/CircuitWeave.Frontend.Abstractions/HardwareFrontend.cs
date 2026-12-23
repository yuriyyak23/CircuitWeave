using System.Collections.Immutable;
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
    string? SourceInputsDigest = null)
{
    public bool RetainBehavioralBoundary { get; init; }
}

public sealed record HardwareAdmissionReport(
    HwAdmissionVerdict Verdict, IReadOnlyList<HwDiagnostic> Diagnostics,
    HwSourceSymbolIdentity? Symbol,
    string LanguageProfile, string? TypedBodyDigest = null);

public sealed record HardwareFrontendResult(
    HardwareAdmissionReport Admission,
    HwDesign? CandidateDesign,
    IReadOnlyList<HwSourceOrigin> SourceMaps,
    IReadOnlyList<string>? OwnedBodySourcePaths = null)
{
    /// <summary>The emitted candidate came from a checked pure BIR with no state or memory accesses.</summary>
    public bool MaterializedPureScalarBir { get; init; }
    public ImmutableArray<byte> BehavioralBoundaryBytes { get; init; } = [];
}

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
        additionalImages is null || additionalImages.Count != 0 ||
            memoryAliasing != HardwareMemoryAliasing.Unspecified
            ? new(false, null, [new("CW-RAM-FE-001", HwDiagnosticSeverity.Error,
                "This RAM frontend does not support the requested explicit initial-image aliasing.")])
            : ExtractBoundedRam(source, moduleName, semanticId, clockPort, readDataPort,
                initialBytes, toolchain, cancellationToken);
}

/// <summary>A source analysis either resolves a legacy RAM candidate or admits a deferred FSM plan.</summary>
public sealed record HardwareRamAnalysis(HwValidationResult Validation, HardwareRamFsmPlan? Fsm = null)
{
    public RamAllocationPlan? RetainedAllocation { get; init; }
}

/// <summary>A reusable lowering capability over one admitted behavioral boundary.</summary>
public sealed class HardwareRamFsmPlan
{
    private readonly Func<string?, CancellationToken, HwValidationResult> build;

    public IRamTransactionState? ReferenceState { get; init; }
    private readonly Func<string?, CancellationToken, RamMaterialization>? lowerWithPlan;

    public HardwareRamFsmPlan(string pin, IRamTransactionState reference,
        Func<string?, CancellationToken, RamMaterialization> lower)
        : this(pin, (opcode, token) => lower(opcode, token).Validation)
    {
        if (reference.BirSha256 != pin) throw new InvalidDataException("Reference and plan BIR pins differ.");
        ReferenceState = reference;
        lowerWithPlan = lower ?? throw new ArgumentNullException(nameof(lower));
    }

    private readonly Func<string?, RamAllocationPlan?, bool, CancellationToken, RamAllocationPlan>? allocate;
    private readonly Func<RamAllocationPlan, CancellationToken, HwValidationResult>? emit;

    public HardwareRamFsmPlan(string pin, IRamTransactionState reference,
        Func<string?, RamAllocationPlan?, bool, CancellationToken, RamAllocationPlan> allocate,
        Func<RamAllocationPlan, CancellationToken, HwValidationResult> emit)
        : this(pin, reference, (opcode, token) =>
        {
            RamAllocationPlan plan = allocate(opcode, null, false, token);
            return new RamMaterialization(emit(plan, token), plan);
        })
    {
        this.allocate = allocate ?? throw new ArgumentNullException(nameof(allocate));
        this.emit = emit ?? throw new ArgumentNullException(nameof(emit));
    }

    public RamAllocationPlan Allocate(string? opcode, RamAllocationPlan? retained, bool exploring, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (allocate is null) throw new NotSupportedException("This frontend does not expose separate allocation.");
        RamAllocationPlan plan = allocate(opcode, retained, exploring, token);
        if (plan.BirSha256 != BirSha256 || plan.Opcode != opcode)
            throw new InvalidDataException("Physical plan differs from the requested BIR or policy.");
        return plan;
    }

    public HwValidationResult MaterializeAllocation(RamAllocationPlan plan, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (emit is null) throw new NotSupportedException("This frontend cannot consume an explicit allocation.");
        // A public or retained plan is untrusted. Resolve every use against the
        // same decoded boundary, without running the allocation search again.
        return emit(Allocate(plan.Opcode, plan, false, token), token);
    }

    public RamMaterialization MaterializeWithPlan(string? opcode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return lowerWithPlan?.Invoke(opcode, token) ?? new(build(opcode, token), null);
    }
    public string? BirSha256 { get; }

    public HardwareRamFsmPlan(Func<CancellationToken, HwValidationResult> materialize)
    {
        ArgumentNullException.ThrowIfNull(materialize);
        build = (opcode, token) => opcode is null ? materialize(token) :
            new(false, null, [new("CW-RAM-VARIANT-001", HwDiagnosticSeverity.Error,
                "This RAM plan does not support temporal sharing.")]);
    }

    public HardwareRamFsmPlan(string birSha256, Func<string?, CancellationToken, HwValidationResult> materialize)
    {
        if (birSha256 is not { Length: 64 } || !birSha256.All(char.IsAsciiHexDigitLower))
            throw new ArgumentException("Expected a canonical SHA-256 BIR pin.", nameof(birSha256));
        BirSha256 = birSha256;
        build = materialize ?? throw new ArgumentNullException(nameof(materialize));
    }

    public HwValidationResult Materialize(CancellationToken cancellationToken = default) =>
        Materialize(null, cancellationToken);

    public HwValidationResult Materialize(string? sharedOpcode, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return build(sharedOpcode, cancellationToken);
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
    Disjoint = 1,
    // SDK opt-in. All byte[] formals share the first image and one SSA chain.
    AllSameStorage = 2,
    // Persistent SDK only. Every byte[] formal names its canonical backing ordinal.
    ExplicitGroups = 3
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
