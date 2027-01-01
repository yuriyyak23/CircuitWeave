using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

/// <summary>Preserve the failed variant and its retained parents without publishing an incomplete set.</summary>
public sealed class RamVariantBackendException : InvalidOperationException
{
    internal RamVariantBackendException(string selection, CompilationResult<ClockedCompilationOutcome> failure,
        string bir, string architecture, string hwir) : base($"RAM variant {selection} failed RTL emission.")
    {
        Selection = selection;
        Failure = failure;
        BirCheckpoint = bir;
        ArchitectureCheckpoint = architecture;
        HwirCheckpoint = hwir;
    }

    public string Selection { get; }
    public CompilationResult<ClockedCompilationOutcome> Failure { get; }
    public string BirCheckpoint { get; }
    public string ArchitectureCheckpoint { get; }
    public string HwirCheckpoint { get; }
    /// <summary>Ordered, unpublished prefix only. The failing selection is excluded.</summary>
    public ImmutableArray<RamVariantCheckpoint> CompletedVariants { get; internal init; } = [];
    public ImmutableArray<RamInfeasibleSelection> PriorRejections { get; internal init; } = [];
}

/// <summary>Capability discovery only. Actual timing comes from the admitted design or handshake plan.</summary>
public sealed record ExecutionModelCapability(string Model, string Scope, string TimingSource,
    string Progress, int? FixedInitiationInterval, string? HardwareProfile);

/// <summary>One admitted input set. The owner supplies the scheduler lifetime and publication policy.</summary>
public sealed partial class HardwareCompiler
{
    public static ImmutableArray<ExecutionModelCapability> ExecutionModels { get; } =
    [
        new("Combinational", "PureScalar", nameof(HwHardwareContract.Timing), "NoClock", null, null),
        new("CycleExact", "ExplicitClockedTransition", nameof(HwHardwareContract.Timing),
            "ResetDominatesHold", null, HwClockedProfiles.PerRegisterReset),
        new("FixedLatency", "Temporal", nameof(HwHardwareContract.Timing),
            "EnabledEdges", null, HwClockedProfiles.Temporal),
        new("AutoScheduled", "SuppliedSolverAndCheckedCertificate", nameof(FixedBindingReport),
            "EnabledEdges", 1, HwClockedProfiles.FixedPipeline),
        new("Pipelined", "DedicatedFixedPipeline", nameof(FixedBindingReport),
            "EnabledEdges", 1, HwClockedProfiles.FixedPipeline),
        new("Elastic", "FixedPipelineWrapperOnly", nameof(ElasticHandshakePlan),
            "GlobalStall", null, HwClockedProfiles.FixedPipeline),
        new("TransactionFsm", "BoundedSingleTransaction", nameof(TransactionFsmTiming),
            "HoldUnlessReset", null, HwClockedProfiles.TransactionFsm)
    ];

    private readonly HardwareFrontendStages scalar;
    private readonly HardwareClockedCompilation clocked;
    private readonly HardwareSchedulingStages scheduling;
    private readonly string request;
    private readonly string snapshot;

    /// <summary>SDK opt-in for a globally stalled wrapper around this session's
    /// unpublished fixed candidate. No verification or promotion is implied.</summary>
    public Task<ElasticPipelineCandidate> LowerElasticAsync<T>(CompilationResult<T> compilation,
        string wrapperModule, CancellationToken token = default) =>
        clocked.LowerElasticAsync(compilation, request, snapshot, wrapperModule, token);

    /// <summary>Re-emit the requested wrapper from the admitted fixed candidate
    /// and compare the entire sidecar with an independently pinned checkpoint.</summary>
    public async Task<ElasticPipelineCandidate> ReplayElasticAsync<T>(CompilationResult<T> compilation,
        string wrapperModule, int outputStages, ReadOnlyMemory<byte> checkpoint, string expectedSha256,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (outputStages is < 0 or > 16 || checkpoint.Length is < 1 or > 4194304)
            throw new InvalidDataException("Invalid elastic stage count or plan size.");
        byte[] owned = checkpoint.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expectedSha256)
            throw new InvalidDataException("Elastic plan pin mismatch.");
        ElasticPipelineCandidate lowered = await clocked.LowerElasticAsync(compilation, request, snapshot, wrapperModule, token, outputStages)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (lowered.HandshakePlan is not { } plan || !owned.AsSpan().SequenceEqual(plan.EncodeCheckpoint()))
            throw new InvalidDataException("Elastic plan differs from the exact fixed candidate or wrapper.");
        return lowered;
    }

    /// <summary>One extra tuple register with independent downstream backpressure.
    /// Only a validated, emitted fixed pipeline can supply the core.</summary>
    public Task<ElasticPipelineCandidate> LowerBufferedElasticAsync<T>(CompilationResult<T> compilation,
        string wrapperModule, CancellationToken token = default) =>
        LowerBufferedElasticAsync(compilation, wrapperModule, 1, token);

    /// <summary>Append one to sixteen independently stalled tuple stages to a
    /// validated fixed pipeline. Latency is expressed in unstalled edges.</summary>
    public Task<ElasticPipelineCandidate> LowerBufferedElasticAsync<T>(CompilationResult<T> compilation,
        string wrapperModule, int outputStages, CancellationToken token)
    {
        if (outputStages is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(outputStages));
        return clocked.LowerElasticAsync(compilation, request, snapshot, wrapperModule, token, outputStages);
    }

    public HardwareCompiler(string requestSha256, string snapshotSha256, IHardwareFrontend frontend,
        IManagedWorkScheduler work, Func<HwValidatedDesign, string> emitSystemVerilog)
    {
        static bool Pin(string pin) => pin is { Length: 64 } && pin.All(char.IsAsciiHexDigitLower);
        if (!Pin(requestSha256) || !Pin(snapshotSha256))
            throw new InvalidDataException("Expected canonical input and request pins.");
        request = requestSha256;
        snapshot = snapshotSha256;
        scalar = new(frontend, new FailClosedHardwareIrValidator(), work);
        clocked = new(work, emitSystemVerilog);
        if (frontend is IPersistentHardwareMemoryFrontend checkpointFrontend)
            persistentMemory = new(checkpointFrontend, work);
        scheduling = new(frontend as IHardwareSchedulingFrontend ??
            throw new ArgumentException("Expected a scheduling frontend."), work);
        Memory = new(frontend as IHardwareMemoryFrontend ??
            throw new ArgumentException("Expected a memory frontend."), work);
    }

    private readonly PersistentHardwareMemoryStages? persistentMemory;
    public HardwareMemoryStages Memory { get; }
    public MemoryStageMetrics? MemoryMetrics => persistentMemory?.Metrics;

    public Task<MemoryBirCheckpointResult> CompileMemoryBirAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string? resumeSha256 = null, CancellationToken token = default,
        CompilerStep stopAfter = CompilerStep.Hwir, string? temporalUnit = null, bool selectCompatibleBir = false) =>
        (persistentMemory ?? throw new InvalidDataException("The RAM frontend cannot retain typed BIR."))
            .CompileAsync(input, snapshot, request, store, resumeSha256, token, stopAfter, temporalUnit, selectCompatibleBir);

    public Task<MemoryBirCheckpointResult> CompileMemoryBirAsync(HardwareMemoryBirRequest input,
        RamStagedPolicy policy, CompilerStageStore store, string? resumeSha256 = null,
        CancellationToken token = default, CompilerStep stopAfter = CompilerStep.Hwir, bool selectCompatibleBir = false) =>
        CompileMemoryBirAsync(input, store, resumeSha256, token, stopAfter, policy.Selection(), selectCompatibleBir);

    /// <summary>Compile from the admitted input or the compatible retained prefix.
    /// Exact physical selection is handled by CompileExactRamAsync and CompileSelectedRamAsync.</summary>
    public async Task<(MemoryBirCheckpointResult? Checkpoint, CompilationResult<ClockedCompilationOutcome> Result)>
        CompileRamAsync(HardwareMemoryBirRequest input, bool emitRtl, CompilerStageStore? store = null,
            string? resumeSha256 = null, string? temporalUnit = null, bool requireFsm = false,
            bool selectCompatibleBir = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(input);
        if (!input.HasValidMemoryBackings())
            throw new InvalidDataException("Invalid RAM backing contract.");
        MemoryBirCheckpointResult? saved = null;
        HardwareRamAnalysis analysis;
        if (store is null)
        {
            if (input.SemanticSnapshotSha256 is not null)
                throw new InvalidDataException("A snapshot-bound memory BIR requires a stage store.");
            if (resumeSha256 is not null || !input.Receivers.IsDefault || input.MemoryBackings is not null)
                throw new InvalidDataException("RAM resume, receiver images and explicit groups require a stage store.");
            analysis = await Memory.AnalyzeBoundedRamAsync(input.Source, input.ModuleName, input.SemanticId,
                input.ClockPort, input.ReadDataPort, input.InitialBytes, input.AdditionalImages,
                input.MemoryAliasing, input.Toolchain, token).ConfigureAwait(false);
        }
        else
        {
            saved = await CompileMemoryBirAsync(input, store, resumeSha256, token, CompilerStep.Hwir,
                temporalUnit, selectCompatibleBir).ConfigureAwait(false);
            if (saved.Validation.Accepted && saved.Allocation is not null)
                return (saved, await CompilePhysicalAsync(Variants(null), saved, temporalUnit, emitRtl, token)
                    .ConfigureAwait(false));
            analysis = new(saved.Validation);
        }
        if (requireFsm && analysis.Validation.Accepted && analysis.Fsm is null &&
            analysis.Validation.Validated?.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.TransactionFsm)
            throw new InvalidDataException("Explicit FSM RAM architecture requires a cyclic transaction FSM analysis.");
        CompilationResult<ClockedCompilationOutcome> result = await Variants(null).CompileRamAsync(analysis, emitRtl, token, temporalUnit)
            .ConfigureAwait(false);
        return (saved, result);
    }

    /// <summary>Never reselect an ancestor or allocate from a BIR-only pin.</summary>
    public Task<MemoryBirCheckpointResult> ResumeRamPhysicalAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string checkpoint, RamStagedPolicy policy, CancellationToken token = default) =>
        (persistentMemory ?? throw new InvalidDataException("The RAM frontend cannot retain typed BIR."))
            .ResumePhysicalAsync(input, snapshot, request, store, checkpoint, policy.Selection(), token);

    /// <summary>Resume a specific physical implementation and emit only from its replayed HWIR.
    /// A backend failure preserves partial HWIR and never returns a publication candidate.</summary>
    public async Task<(MemoryBirCheckpointResult Checkpoint, CompilationResult<ClockedCompilationOutcome> Result)>
        CompileExactRamAsync(HardwareMemoryBirRequest input, CompilerStageStore store, string checkpoint,
            RamStagedPolicy policy, CancellationToken token = default)
    {
        MemoryBirCheckpointResult saved = await ResumeRamPhysicalAsync(input, store, checkpoint, policy, token).ConfigureAwait(false);
        if (checkpoint != saved.ArchitectureCheckpointSha256 && checkpoint != saved.CheckpointSha256)
            throw new InvalidDataException("Exact resume replaced the selected physical checkpoint.");
        return (saved, await CompilePhysicalAsync(Variants(null), saved, policy.Selection(), true, token)
            .ConfigureAwait(false));
    }

    /// <summary>Replay exactly the selected HWIR checkpoint and emit its RTL.</summary>
    public async Task<(MemoryBirCheckpointResult Checkpoint, CompilationResult<ClockedCompilationOutcome> Result)>
        ReplayExactRamHwirAsync(HardwareMemoryBirRequest input, CompilerStageStore store, string checkpoint,
            RamStagedPolicy policy, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        PersistentHardwareMemoryStages stages = persistentMemory ??
            throw new InvalidDataException("The RAM frontend cannot retain typed BIR.");
        string? opcode = policy.Selection();
        MemoryBirCheckpointResult saved = await stages.ResumePhysicalAsync(input, snapshot, request, store,
            checkpoint, opcode, token, requireHwir: true).ConfigureAwait(false);
        if (saved.CheckpointSha256 != checkpoint || saved.ReplayedHwirSha256 is not { } hwir ||
            !HardwareBuildSession.IsSha256(hwir))
            throw new InvalidDataException("Exact replay replaced the selected HWIR checkpoint or lost its pin.");
        token.ThrowIfCancellationRequested();
        CompilationResult<ClockedCompilationOutcome> result = await CompilePhysicalAsync(Variants(null), saved,
            opcode, true, token).ConfigureAwait(false);
        return (saved, result);
    }

    /// <summary>Emit one approved HWIR row from SDK exploration. The caller pins
    /// the row independently. The stored lineage and bounds are replayed before
    /// invoking the backend. A prior candidate never transfers run authority.</summary>
    public async Task<(MemoryBirCheckpointResult Checkpoint, CompilationResult<ClockedCompilationOutcome> Result)>
        CompileSelectedRamAsync(HardwareMemoryBirRequest input, CompilerStageStore store,
            RamVariantCheckpoint selected, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selected);
        token.ThrowIfCancellationRequested();
        if (selected.Selection is not { Length: > 0 and <= 128 } || selected.RtlSha256 is not null ||
            selected.Selection != "dedicated" && !RamAllocationPlan.SupportsTemporalUnit(selected.Selection))
            throw new InvalidDataException("Expected an HWIR-only RAM exploration selection.");
        string? opcode = selected.Selection == "dedicated" ? null : selected.Selection;
        PersistentHardwareMemoryStages stages = persistentMemory ?? throw new InvalidDataException("The RAM frontend cannot retain typed BIR.");
        MemoryBirCheckpointResult saved = await stages.ResumePhysicalAsync(input, snapshot, request, store,
            selected.HwirCheckpointSha256, opcode, token).ConfigureAwait(false);
        if (saved.CheckpointSha256 != selected.HwirCheckpointSha256 ||
            saved.ArchitectureCheckpointSha256 != selected.ArchitectureCheckpointSha256 ||
            saved.BirCheckpointSha256 != selected.BirCheckpointSha256 || saved.BirSha256 != selected.BirSha256 ||
            saved.ReferenceState is not { } reference || saved.Allocation is not { } allocation ||
            reference.MaximumEnabledEdges != selected.LogicalMaximumEnabledEdges ||
            allocation.MaximumEnabledEdges(reference.MaximumEnabledEdges) != selected.PhysicalMaximumEnabledEdges ||
            saved.Validation.Validated is not { } design || design.Design.Modules is not [var module])
            throw new InvalidDataException("Exploration row differs from the retained physical stage chain.");
        token.ThrowIfCancellationRequested();
        if (saved.ReplayedHwirSha256 is not { } hwir || selected.HwirSha256 != hwir ||
            selected.Metrics != RamArchitectureMetrics.Read(module, selected.BirSha256, hwir, opcode))
            throw new InvalidDataException("Exploration metrics or HWIR pin differ from the selected design.");
        CompilationResult<ClockedCompilationOutcome> result = await CompilePhysicalAsync(Variants(null), saved, opcode, true, token).ConfigureAwait(false);
        return (saved, result);
    }

    private async Task<CompilationResult<ClockedCompilationOutcome>> CompilePhysicalAsync(
        HardwareVariantCompiler compiler, MemoryBirCheckpointResult saved, string? opcode, bool emitRtl,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (saved.Stages.Keys.IsDefaultOrEmpty || saved.Stages.Keys[^1].Step != CompilerStep.Hwir ||
            saved.BirCheckpointSha256 is not { } parent || !HardwareBuildSession.IsSha256(parent) ||
            saved.ArchitectureCheckpointSha256 is not { } architecture || !HardwareBuildSession.IsSha256(architecture) ||
            saved.CheckpointSha256 is not { } hwir || !HardwareBuildSession.IsSha256(hwir) ||
            saved.BirSha256 is not { } bir || !HardwareBuildSession.IsSha256(bir) ||
            saved.Allocation is not { } allocation || allocation.Opcode != opcode || allocation.BirSha256 != bir ||
            saved.ReferenceState?.BirSha256 != bir || !saved.Validation.Accepted ||
            saved.Validation.Validated is not { } design)
            throw new InvalidDataException("Expected the complete retained transaction and physical stage chain.");
        CompilationResult<ClockedCompilationOutcome> result = await compiler.CompileRamAsync(new(saved.Validation) { RetainedAllocation = allocation },
            emitRtl, token, opcode, bir, saved.ReferenceState).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (saved.ReplayedHwirSha256 is { } replayed &&
            result.Outcome is CompilerOutcome.CandidateOnly or CompilerOutcome.BackendFailed &&
            result.HwirSha256 != replayed)
            throw new InvalidDataException("Backend result lost the selected HWIR identity.");
        if (result.Outcome == CompilerOutcome.CandidateOnly)
        {
            (ClockedCandidate? candidate, HwValidatedDesign? reopened) = result.OpenClockedPublication(request, snapshot);
            if (!ReferenceEquals(result.Profile.Allocation, allocation) ||
                reopened.CanonicalDigest != design.CanonicalDigest ||
                candidate.HwirSha256 != result.HwirSha256 || emitRtl != (candidate.RtlSha256 is not null) ||
                result.Profile.LoopBound is not { } witness || witness.RequestSha256 != request ||
                witness.SnapshotSha256 != snapshot || witness.Loop.BirSha256 != bir ||
                witness.Architecture.SharedOpcode != opcode || witness.HwirSha256 != candidate.HwirSha256 ||
                witness.RtlSha256 != candidate.RtlSha256)
                throw new InvalidDataException("Emitted candidate differs from the retained physical plan.");
        }
        else if (result.Outcome == CompilerOutcome.BackendFailed &&
            (!ReferenceEquals(result.Profile.Allocation, allocation) ||
                result.OpenPartialHwir(request, snapshot).CanonicalDigest != design.CanonicalDigest))
            throw new InvalidDataException("Backend failure differs from the retained physical plan.");
        return result;
    }

    public const string DefaultRamVariantCapacity = "add2,mul2";

    public static bool ValidRamVariantCapacities(IReadOnlyList<string> capacities) =>
        capacities.Count is > 0 and <= RamCapacitySearch.MaximumPairs &&
        capacities.All(value => value?.StartsWith("add", StringComparison.Ordinal) == true && RamAllocationPlan.TryChannelCounts(value, out _, out _)) &&
        capacities.Distinct(StringComparer.Ordinal).Count() == capacities.Count;

    public static ImmutableArray<string> RamVariantSelections(IReadOnlyList<string> capacities, bool allowEmpty = false)
    {
        if (!(allowEmpty && capacities.Count == 0) && !ValidRamVariantCapacities(capacities))
            throw new InvalidDataException("RAM variant capacities must be distinct addN,mulM pairs with positive channel counts.");
        return ["dedicated", "add,mul", "mul3", .. capacities];
    }

    /// <summary>Build the bounded stateful architecture comparison from one retained BIR.</summary>
    public async Task<ImmutableArray<RamVariantCheckpoint>> CompileRamVariantsAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string birCheckpoint, CancellationToken token = default, bool emitRtl = false,
        IReadOnlyList<string>? capacities = null, RamCapacitySearch? search = null) =>
        (await ExploreRamVariantsAsync(input, store, birCheckpoint, token, emitRtl, capacities, search)
            .ConfigureAwait(false)).Variants;

    public Task<RamVariantSearchResult> ExploreRamVariantsAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, string? birCheckpoint = null, CancellationToken token = default, bool emitRtl = false,
        IReadOnlyList<string>? capacities = null, RamCapacitySearch? search = null, RamPhysicalBudget? budget = null)
        => ExploreCoreAsync(input, store, birCheckpoint, token, emitRtl, capacities, search, budget, false);

    public async Task<RamExplorationReport> ExploreRamStructureAsync(HardwareMemoryBirRequest input, CompilerStageStore store,
        string? birCheckpoint = null, CancellationToken token = default, IReadOnlyList<string>? capacities = null,
        RamCapacitySearch? search = null, RamPhysicalBudget? budget = null) =>
        (await ExploreCoreAsync(input, store, birCheckpoint, token, false, capacities, search, budget, true)
            .ConfigureAwait(false)).Report ?? throw new InvalidDataException("Missing structural exploration report.");

    /// <summary>Bounded structural exploration. Only checkpoints and measurements
    /// escape this call, never the full set of live compiler designs.</summary>
    public Task<RamExplorationReport> ExploreRamArchitecturesAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, RamArchitectureIntent intent, string? birCheckpoint = null,
        CancellationToken token = default) =>
        ExploreRamArchitecturesCoreAsync(input, store, intent, birCheckpoint, null, token);

    /// <summary>Observe each feasible unpublished HWIR with its allocation, timing and control
    /// witness on the same admitted BIR. Delivery is ordered and awaited before the next plan.
    /// A cancelled search can deliver a prefix. A callback receives no workspace authority.</summary>
    public Task<RamExplorationReport> ExploreRamArchitecturesAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, RamArchitectureIntent intent, string? birCheckpoint,
        Func<RamVariantCheckpoint, CompilationResult<ClockedCompilationOutcome>, CancellationToken, ValueTask> onCandidate,
        CancellationToken token = default) =>
        ExploreRamArchitecturesCoreAsync(input, store, intent, birCheckpoint,
            onCandidate ?? throw new ArgumentNullException(nameof(onCandidate)), token);

    private async Task<RamExplorationReport> ExploreRamArchitecturesCoreAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, RamArchitectureIntent intent, string? birCheckpoint,
        Func<RamVariantCheckpoint, CompilationResult<ClockedCompilationOutcome>, CancellationToken, ValueTask>? onCandidate,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(intent);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(RamArchitectureIntent.MaximumSeconds));
        try
        {
            return (await ExploreCoreAsync(input, store, birCheckpoint, limit.Token, false, null, null,
                intent.OperatorBudget, true, intent, onCandidate).ConfigureAwait(false)).Report
                ?? throw new InvalidDataException("Missing RAM architecture report.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && limit.IsCancellationRequested)
        {
            throw new RamSearchTimeoutException();
        }
    }

    private sealed class RamSearchTimeoutException()
        : TimeoutException("RAM architecture search exceeded its time budget.");

    /// <summary>Typed SDK adapter. Corrupt checkpoints and broken compiler invariants still throw.</summary>
    public async Task<RamSynthesisResult> SynthesizeRamAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, RamArchitectureIntent intent, string? birCheckpoint = null,
        CancellationToken token = default)
        => await SynthesizeRamAsync(input, store, intent, birCheckpoint,
            TimeSpan.FromSeconds(RamArchitectureIntent.MaximumSeconds), token).ConfigureAwait(false);

    /// <summary>Typed SDK adapter with a caller-selected bounded wall-clock search budget.</summary>
    public async Task<RamSynthesisResult> SynthesizeRamAsync(HardwareMemoryBirRequest input,
        CompilerStageStore store, RamArchitectureIntent intent, string? birCheckpoint,
        TimeSpan searchBudget, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (searchBudget <= TimeSpan.Zero || searchBudget > TimeSpan.FromSeconds(RamArchitectureIntent.MaximumSeconds))
            throw new ArgumentOutOfRangeException(nameof(searchBudget), "Search budget must be positive and within the supported maximum.");
        if (token.IsCancellationRequested)
            return new(RamSynthesisStatus.Cancelled, "callerCancelled") { CompletedSelectionCount = 0 };
        if (persistentMemory is null) return new(RamSynthesisStatus.Unsupported, "missingPersistentFrontend");
        if (intent.OperatorBudget is { Add: < 0 } or { Mul: < 0 })
            return new(RamSynthesisStatus.Unsupported, "invalidOperatorBudget");
        ImmutableArray<string> selections;
        try { selections = intent.Selections(); }
        catch (InvalidDataException) { return new(RamSynthesisStatus.Unsupported, "unsupportedPolicy"); }

        ImmutableArray<RamVariantCheckpoint>.Builder prefix = ImmutableArray.CreateBuilder<RamVariantCheckpoint>();
        int completedSelections = 0;
        RamInterruptedSearchIdentity? admittedIdentity = null;
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(searchBudget);
        ValueTask RecordCandidate(RamVariantCheckpoint candidate,
            CompilationResult<ClockedCompilationOutcome> _, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (admittedIdentity is null || completedSelections >= selections.Length ||
                selections[completedSelections] != candidate.Selection ||
                admittedIdentity.BirCheckpointSha256 != candidate.BirCheckpointSha256 ||
                admittedIdentity.BirSha256 != candidate.BirSha256)
                throw new InvalidDataException("Interrupted RAM prefix differs from the admitted search.");
            prefix.Add(candidate with { Candidate = null });
            return ValueTask.CompletedTask;
        }

        RamSynthesisResult Interrupted(RamSynthesisStatus status, string reason) =>
            new(status, reason) { InterruptedPrefix = prefix.ToImmutable(),
                CompletedSelectionCount = completedSelections, InterruptedIdentity = admittedIdentity };

        try
        {
            RamVariantSearchResult search = await ExploreCoreAsync(input, store, birCheckpoint, limit.Token, false, null, null,
                intent.OperatorBudget, true, intent, RecordCandidate, count => completedSelections = count,
                identity => admittedIdentity = identity).ConfigureAwait(false);
            RamExplorationReport report = search.Report ?? throw new InvalidDataException("Missing RAM architecture report.");
            limit.Token.ThrowIfCancellationRequested();
            if (!report.Variants.IsEmpty) return new(RamSynthesisStatus.Feasible, "candidateFound", report);
            // Resource minima apply only to the selected implementations. A failed
            // coloring, a measured overrun or an unsupported lane count is no proof.
            bool proven = report.Infeasible.Length == report.RequestedSelections.Length &&
                !report.Infeasible.IsEmpty && report.Infeasible.All(r => !r.SearchExhausted &&
                    (r.IsLowerBound && r.Required is { } minimum && r.Available is { } budget &&
                     !budget.Allows(minimum) || r.AtomicWriteDemand is not null));
            return proven ? new(RamSynthesisStatus.ProvenInfeasible, "enumeratedPlanLowerBounds", report)
                : new(RamSynthesisStatus.SearchExhausted, "noFeasiblePlanFound", report);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { return Interrupted(RamSynthesisStatus.Cancelled, "callerCancelled"); }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        { return Interrupted(RamSynthesisStatus.SearchExhausted, "timeBudgetExceeded"); }
        catch (RamVariantBackendException error)
        { return new(RamSynthesisStatus.BackendFailed, "backendFailed", BackendFailure: error); }
    }

    /// <summary>Explore one admitted transaction and replay the highest-ranked feasible HWIR.
    /// Backend failure retains the selected HWIR and never silently selects a different plan.</summary>
    public async Task<(RamSynthesisResult Search, RamVariantCheckpoint? Selected,
        CompilationResult<ClockedCompilationOutcome>? Compilation)> CompileRankedRamAsync(
        HardwareMemoryBirRequest input, CompilerStageStore store, RamArchitectureIntent intent,
        ImmutableArray<string> priorities, string? birCheckpoint = null, CancellationToken token = default)
    {
        RamStructuralComparison.ValidatePriorities(priorities);
        RamSynthesisResult search = await SynthesizeRamAsync(input, store, intent, birCheckpoint, token).ConfigureAwait(false);
        if (search.Status != RamSynthesisStatus.Feasible) return (search, null, null);
        RamExplorationReport report = search.Report ?? throw new InvalidDataException("Feasible search omitted its physical rows.");
        RamStructuralRow winner = RamStructuralComparison.Rank(report, priorities, token).First();
        RamVariantCheckpoint selected = report.Variants.Single(row => row.Selection == winner.Selection);
        try
        {
            (MemoryBirCheckpointResult _, CompilationResult<ClockedCompilationOutcome>? compilation) = await CompileSelectedRamAsync(input, store, selected, token).ConfigureAwait(false);
            if (compilation.Outcome == CompilerOutcome.BackendFailed)
            {
                RamVariantBackendException failure = new RamVariantBackendException(selected.Selection, compilation,
                    selected.BirCheckpointSha256, selected.ArchitectureCheckpointSha256, selected.HwirCheckpointSha256);
                return (new(RamSynthesisStatus.BackendFailed, "backendFailed", report, failure), selected, compilation);
            }
            if (compilation.Outcome != CompilerOutcome.CandidateOnly ||
                compilation.Profile.Candidate?.RtlSha256 is null || compilation.HwirSha256 != selected.HwirSha256)
                throw new InvalidDataException("Ranked compilation omitted the selected physical candidate.");
            return (search, selected, compilation);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return (new(RamSynthesisStatus.Cancelled, "callerCancelled", report), selected, null);
        }
    }

    private async Task<RamVariantSearchResult> ExploreCoreAsync(HardwareMemoryBirRequest input, CompilerStageStore store,
        string? birCheckpoint, CancellationToken token, bool emitRtl, IReadOnlyList<string>? capacities,
        RamCapacitySearch? search, RamPhysicalBudget? budget, bool allowMissingBase, RamArchitectureIntent? intent = null,
        Func<RamVariantCheckpoint, CompilationResult<ClockedCompilationOutcome>, CancellationToken, ValueTask>? onCandidate = null,
        Action<int>? onSelectionCompleted = null, Action<RamInterruptedSearchIdentity>? onBirAdmitted = null)
    {
        if (budget is not null && emitRtl)
            throw new InvalidDataException("Budget-constrained exploration stops at HWIR.");
        if (budget is { Add: < 0 } or { Mul: < 0 }) throw new ArgumentOutOfRangeException(nameof(budget));
        token.ThrowIfCancellationRequested();
        if (capacities is { Count: > RamCapacitySearch.MaximumPairs })
            throw new InvalidDataException("Too many explicit RAM capacity pairs.");
        ImmutableArray<RamInfeasibleSelection>.Builder rejected = ImmutableArray.CreateBuilder<RamInfeasibleSelection>();
        if (search is not null && (capacities is not null || !search.Valid))
            throw new InvalidDataException("Invalid RAM capacity search.");
        ImmutableArray<string> selections = intent is not null ? intent.Selections() : search is null
            ? RamVariantSelections(capacities ?? [DefaultRamVariantCapacity])
            : RamVariantSelections(search.Policies().ToArray());
        if (birCheckpoint is not null && !HardwareBuildSession.IsSha256(birCheckpoint))
            throw new InvalidDataException("RAM variant selection requires a pinned BIR checkpoint.");
        PersistentHardwareMemoryStages memoryStages = persistentMemory ?? throw new InvalidDataException("The RAM frontend cannot retain typed BIR.");
        PersistentHardwareMemoryStages.VariantIndex index = new PersistentHardwareMemoryStages.VariantIndex();
        MemoryBirCheckpointResult common = await memoryStages.DiscoverBatchAsync(input, snapshot, request, store, index, token, birCheckpoint)
            .ConfigureAwait(false);
        birCheckpoint ??= common.BirCheckpointSha256;
        if (birCheckpoint is null || common.BirCheckpointSha256 != birCheckpoint || common.BirSha256 is not { } bir ||
            common.ReferenceState?.BirSha256 != bir || !common.Validation.Accepted)
            throw new InvalidDataException("Expected an admitted cyclic BIR with reference execution.");

        if (!index.Opened.TryGetValue(birCheckpoint, out (CompilerStageGraph Graph, byte[] Payload) validatedBir))
            throw new InvalidDataException("Batch discovery omitted the admitted BIR envelope.");
        if (onBirAdmitted is not null && intent is not null)
            onBirAdmitted(new(request, snapshot, birCheckpoint, bir, intent.IntentSha256()));
        PersistentHardwareMemoryStages.BatchBir batch = new PersistentHardwareMemoryStages.BatchBir(birCheckpoint, validatedBir.Graph, validatedBir.Payload,
            budget, index, common.ReferenceState, allowMissingBase, intent);
        HardwareVariantCompiler compiler = Variants(null);
        ImmutableArray<RamStructuralRow>.Builder structural = ImmutableArray.CreateBuilder<RamStructuralRow>();
        ImmutableArray<RamOperatorUsage>.Builder achieved = ImmutableArray.CreateBuilder<RamOperatorUsage>();
        ImmutableArray<RamVariantCheckpoint>.Builder rows = ImmutableArray.CreateBuilder<RamVariantCheckpoint>(selections.Length);
        foreach (string selection in selections)
        {
            onSelectionCompleted?.Invoke(rows.Count + rejected.Count);
            string? opcode = selection == "dedicated" ? null : selection;
            token.ThrowIfCancellationRequested();
            MemoryBirCheckpointResult saved;
            try
            {
                saved = await memoryStages.CompileBatchVariantAsync(input, snapshot, request, store, batch, opcode, token)
                    .ConfigureAwait(false);
            }
            catch (RamTimingLimitException exceeded) when (intent is not null)
            {
                rejected.Add(new(selection, exceeded.Message, null) { Timing = exceeded.Timing });
                continue;
            }
            catch (RamOperatorLimitException exceeded) when (budget is not null)
            {
                rejected.Add(new(selection, exceeded.Message, exceeded.Minimum)
                    { Available = budget, IsLowerBound = true });
                continue;
            }
            catch (RamCapacityUnavailableException unavailable) when (allowMissingBase || budget is not null || search is not null &&
                RamAllocationPlan.TryChannelCounts(opcode, out _, out _))
            {
                rejected.Add(new(selection, unavailable.Message, null)
                {
                    SearchExhausted = unavailable.SearchExhausted,
                    AtomicWriteDemand = unavailable.AtomicWriteDemand
                });
                continue;
            }
            if (saved.BirCheckpointSha256 != birCheckpoint || saved.BirSha256 != bir ||
                saved.ArchitectureCheckpointSha256 is not { } architecture || saved.CheckpointSha256 is not { } hwir ||
                saved.Allocation is not { } allocation || allocation.Opcode != opcode || allocation.BirSha256 != bir)
                throw new InvalidDataException("RAM variant checkpoint lost its BIR or architecture binding.");
            RamPhysicalBudget required;
            if (saved.Validation.Validated is { } validated)
            {
                required = RamPhysicalBudget.Count(validated.Design.Modules.Single());
                if (budget is not null && !budget.Allows(required))
                {
                    rejected.Add(new(selection, "Physical ADD/MUL operator budget exceeded.", required) { Available = budget });
                    continue;
                }
            }
            else throw new InvalidDataException("RAM budget accounting requires validated HWIR.");
            CompilationResult<ClockedCompilationOutcome> result = await CompilePhysicalAsync(compiler, saved, opcode, emitRtl, token).ConfigureAwait(false);
            if (result.Outcome == CompilerOutcome.BackendFailed)
            {
                throw new RamVariantBackendException(selection, result, birCheckpoint, architecture, hwir)
                {
                    CompletedVariants = rows.ToImmutable(),
                    PriorRejections = rejected.ToImmutable()
                };
            }
            if (result.Outcome != CompilerOutcome.CandidateOnly)
                throw new InvalidDataException("RAM variant refused: " + string.Join(", ", result.Diagnostics.Select(d => d.Message)));
            ClockedCandidate candidate = result.Profile.Candidate!;
            RamControlBinding witness = result.Profile.LoopBound!;
            RamStructuralRow measured = RamStructuralComparison.Measure(selection, validated.Design, allocation,
                witness, candidate.TransactionTiming ?? throw new InvalidDataException("Missing RAM timing."));
            if (measured.PhysicalOperators != required)
                throw new InvalidDataException("Candidate and checkpoint physical counts differ.");
            if (intent is not null && (measured.Timing.MaximumEnabledEdges > intent.MaximumEnabledEdges ||
                measured.DeclaredInitiationIntervalCeilingEnabledEdges > intent.MaximumInitiationInterval))
            {
                rejected.Add(new(selection, "Declared transaction timing exceeds the requested bound.", null)
                {
                    Timing = new(measured.Timing.MaximumEnabledEdges, measured.DeclaredInitiationIntervalCeilingEnabledEdges)
                });
                continue;
            }
            achieved.Add(new(selection, required));
            structural.Add(measured);
            rows.Add(new(selection, birCheckpoint, bir, architecture, hwir, candidate.HwirSha256,
                witness.Architecture, witness.Loop.MaximumEnabledEdges, allocation.MaximumEnabledEdges(witness.Loop.MaximumEnabledEdges))
            {
                RtlSha256 = candidate.RtlSha256, Candidate = intent is null ? result : null,
                ScheduleSha256 = onCandidate is not null && allocation.MemorySchedule is { } schedule
                    ? Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(schedule, JsonSerializerOptions.Web)))
                    : null
            });
            if (onCandidate is not null)
            {
                token.ThrowIfCancellationRequested();
                if (result.ManifestSha256 is not null || candidate.RtlSha256 is not null ||
                    result.RequestSha256 != request || result.SnapshotSha256 != snapshot ||
                    result.Profile.Allocation?.BirSha256 != bir || witness.Loop.BirSha256 != bir ||
                    result.HwirSha256 != candidate.HwirSha256)
                    throw new InvalidDataException("RAM candidate differs from the admitted exploration.");
                await onCandidate(rows[^1], result, token).ConfigureAwait(false);
            }
        }
        onSelectionCompleted?.Invoke(rows.Count + rejected.Count);
        token.ThrowIfCancellationRequested();
        ImmutableArray<RamVariantCheckpoint> feasible = rows.ToImmutable();
        ImmutableArray<RamInfeasibleSelection> infeasible = rejected.ToImmutable();
        ImmutableArray<RamStructuralRow> measurements = structural.ToImmutable();
        RamExplorationReport report = new RamExplorationReport(request, snapshot, birCheckpoint, bir, search, selections,
            budget, common.ReferenceState.LoopBound, common.ReferenceState.BankLayouts, common.ReferenceState.FieldLayouts,
            feasible, measurements, infeasible, RamStructuralComparison.Pareto(measurements, token))
            { Intent = intent, MemorySsa = common.ReferenceState.MemorySsa };
        token.ThrowIfCancellationRequested();
        return new(feasible, infeasible, budget)
        {
            BirCheckpointSha256 = birCheckpoint, BirSha256 = bir, Achieved = achieved.ToImmutable(), Report = report
        };
    }

    public Task<HardwareSemanticGraph> AnalyzeAsync(ImmutableArray<ScheduleRootSource> roots,
        CancellationToken token = default)
    {
        RequireRoots(roots);
        return scheduling.AnalyzeAsync(roots, token);
    }

    public async Task<HardwareSemanticGraph> AnalyzeAsync(ImmutableArray<ScheduleRootSource> roots,
        CompilerStageStore store, string resumeSha256, CancellationToken token = default)
    {
        RequireRoots(roots);
        (CompilerStageGraph Graph, byte[] Payload) entry = store.Open(resumeSha256, token);
        HardwareVariantCompiler.Checkpoint payload = HardwareVariantCompiler.ReadCheckpoint(entry.Graph, entry.Payload);
        if (payload.Semantic is not { Length: > 0 } retained)
            throw new InvalidDataException("Exact resume requires a retained semantic payload. Request fresh analysis explicitly.");
        HardwareSemanticGraph reprojected = await scheduling.AnalyzeAsync(roots, token).ConfigureAwait(false);
        HardwareSemanticGraph graph = SemanticCheckpointCodec.Decode(retained, reprojected.RootBindings, reprojected, token);
        HardwareVariantCompiler.RequirePrefix(HardwareVariantCompiler.SemanticStages(graph), entry.Graph);
        graph.Resume = (store.InstanceIdentity, resumeSha256, entry.Graph, payload);
        token.ThrowIfCancellationRequested();
        return graph;
    }

    /// <summary>Resolve an independently retained BIR key from a previous stage graph.
    /// A miss does not rebuild. A match is checked against a fresh source projection.
    /// Reuse the returned address as the variant resume pin.</summary>
    public async Task<(HardwareSemanticGraph Graph, string CheckpointSha256)?> FindScalarBirAsync(
        ImmutableArray<ScheduleRootSource> roots, CompilerStageStore store, CompilerStageKey bir,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        RequireRoots(roots);
        token.ThrowIfCancellationRequested();
        if (bir is not { Step: CompilerStep.Bir, Dependencies.IsDefault: false } ||
            bir.Dependencies is not [var parent] ||
            !HardwareBuildSession.IsSha256(parent) || !HardwareBuildSession.IsSha256(bir.Digest))
            throw new InvalidDataException("Expected a single-parent scalar BIR key.");
        CompilerStageGraph semantic = new([new(CompilerStep.Semantic, parent, []), bir]);
        (string Address, CompilerStageGraph Graph, byte[] Payload)[] matches = store.Discover(semantic, CompilerStep.Bir, token)
            .Where(item => item.Graph.Keys[^1].Step == CompilerStep.Bir).Take(2).ToArray();
        token.ThrowIfCancellationRequested();
        if (matches.Length > 1)
            throw new InvalidDataException("Compatible scalar BIR discovery is ambiguous.");
        if (matches.Length == 0) return null;
        (string Address, CompilerStageGraph Graph, byte[] Payload) match = matches[0];
        HardwareVariantCompiler.Checkpoint checkpoint = HardwareVariantCompiler.ReadCheckpoint(match.Graph, match.Payload);
        HardwareVariantCompiler.RequirePrefix(semantic, match.Graph);
        if (checkpoint.Semantic is not { Length: > 0 } retained)
            throw new InvalidDataException("Discovered scalar BIR has no semantic checkpoint.");
        HardwareSemanticGraph reprojected = await scheduling.AnalyzeAsync(roots, token).ConfigureAwait(false);
        HardwareSemanticGraph recovered = SemanticCheckpointCodec.Decode(retained, reprojected.RootBindings, reprojected, token);
        HardwareVariantCompiler.RequirePrefix(HardwareVariantCompiler.SemanticStages(recovered), match.Graph);
        recovered.Resume = (store.InstanceIdentity, match.Address, match.Graph, checkpoint);
        token.ThrowIfCancellationRequested();
        return (recovered, match.Address);
    }

    private void RequireRoots(ImmutableArray<ScheduleRootSource> roots)
    {
        if (roots.IsDefaultOrEmpty || roots.Length > 16 ||
            roots.Any(root => root?.Request?.SourceInputsDigest != snapshot ||
                string.IsNullOrWhiteSpace(root.Binding?.BindingId)) ||
            roots.Select(root => root.Binding.BindingId).Distinct(StringComparer.Ordinal).Count() != roots.Length)
            throw new InvalidDataException("Expected distinct scheduling roots from the admitted snapshot.");
    }

    public HardwareVariantCompiler Variants(
        Func<ScheduleProblemInput, CancellationToken, Task<ScheduleCertificate>>? solver,
        ScheduleStageStore? store = null, string? resumeScheduleSha256 = null,
        CompilerStageStore? stageStore = null, string? resumeStageSha256 = null) =>
        new(scheduling, clocked, solver, store, resumeScheduleSha256, request, snapshot, stageStore, resumeStageSha256, Memory);

    public async Task<CompilationResult<HardwareRootCompilation>> CompileAsync(
        HardwareSourceRequest source, HardwareBindingEntry binding, CancellationToken token = default)
    {
        if (source.SourceInputsDigest != snapshot)
            throw new InvalidDataException("Scalar source differs from the admitted snapshot.");
        Guid run = Guid.NewGuid();
        HardwareRootCompilation root = await scalar.CompileAsync(source, binding, token).ConfigureAwait(false);
        IEnumerable<HwDiagnostic> diagnostics = root.Frontend.Admission.Diagnostics.Concat(root.Validation?.Diagnostics ?? []);
        string? digest = null;
        byte[]? bytes = null;
        ImmutableArray<CompilerArtifact> artifacts = [];
        if (root.Outcome == CompilerOutcome.CandidateOnly)
        {
            bytes = new CanonicalHwirSerializer().Serialize(root.Validation!.Validated!);
            digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            artifacts = [new("root-design", "HardwareIr", "root.hwir.json", bytes.Length, digest)];
        }
        token.ThrowIfCancellationRequested();
        return new CompilationResult<HardwareRootCompilation>(run, request, snapshot, digest, root.Outcome, [.. diagnostics],
            Stages(root.Validation, false), artifacts, null, root).BindResult(bytes);
    }

    public async Task<CompilationResult<ClockedCompilationOutcome>> CompileAsync(
        ClockedCompilationRequest input, CancellationToken token = default)
    {
        Guid run = Guid.NewGuid();
        ClockedCompilationOutcome result = await clocked.CompileAsync(input, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return ClockedResult(run, request, snapshot, input.Validation, result);
    }

    internal static CompilationResult<ClockedCompilationOutcome> ClockedResult(Guid run, string request,
        string snapshot, HwValidationResult validation, ClockedCompilationOutcome result)
    {
        // A backend refusal cannot retract a validated design. Keep the HWIR pin and
        // bytes available for diagnostics without populating the publication candidate.
        ClockedCandidate? candidate = result.Outcome switch
        {
            CompilerOutcome.BackendFailed when result.Candidate is null &&
                result.PartialHwir is { RtlSha256: null } partial => partial,
            CompilerOutcome.CandidateOnly when result.PartialHwir is null &&
                result.Candidate is { } complete => complete,
            CompilerOutcome.Refused or CompilerOutcome.NeedsContract or CompilerOutcome.Cancelled
                when result.Candidate is null && result.PartialHwir is null => null,
            _ => throw new InvalidDataException("Inconsistent clocked result and retained HWIR.")
        };
        ImmutableArray<CompilerArtifact>.Builder artifacts = ImmutableArray.CreateBuilder<CompilerArtifact>();
        if (candidate is not null)
        {
            artifacts.Add(new("transition-design", "HardwareIr", "transition.hwir.json",
                candidate.HwirLength, candidate.HwirSha256));
            if (candidate.RtlSha256 is { } rtl)
                artifacts.Add(new("transition-rtl", "SystemVerilog", "transition.sv", candidate.RtlLength, rtl));
        }
        return new CompilationResult<ClockedCompilationOutcome>(run, request, snapshot, candidate?.HwirSha256,
            result.Outcome, result.Diagnostics,
            Stages(result.Outcome == CompilerOutcome.Refused ? validation with { Accepted = false } : validation,
                candidate?.RtlSha256 is not null, result.Outcome == CompilerOutcome.BackendFailed), artifacts.ToImmutable(), null, result).BindResult();
    }

    private static ImmutableArray<CompilationStageRecord> Stages(HwValidationResult? validation, bool rtl, bool backendFailed = false) =>
        [.. Enum.GetValues<CompilationStage>().Select(step =>
        {
            CompilationStageStatus status = step switch
            {
                CompilationStage.SourceAdmission when validation is null => CompilationStageStatus.Refused,
                CompilationStage.SourceAdmission => CompilationStageStatus.Completed,
                CompilationStage.HardwareIrValidation when validation is not null =>
                    validation.Accepted && validation.Validated is not null
                        ? CompilationStageStatus.Completed : CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when backendFailed => CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when rtl => CompilationStageStatus.Completed,
                _ => CompilationStageStatus.NotRun
            };
            return new CompilationStageRecord(step, status, backendFailed && step == CompilationStage.RtlEmission
                ? "RTL emission failed. Validated HWIR is available for inspection only." : status == CompilationStageStatus.NotRun
                ? "No claim for this stage." : "Candidate compilation.");
        })];
}
