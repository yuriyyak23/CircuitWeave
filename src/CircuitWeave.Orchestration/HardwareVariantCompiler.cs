using System.Collections.Immutable;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

/// <summary>Scalar workspace lookup keys only. Store admission and current root checks remain mandatory.</summary>
public sealed class ScalarResumePrefix
{
    private ScalarResumePrefix(CompilerStageKey bir) => Bir = bir;
    public CompilerStageKey Bir { get; }
    public string SemanticStageSha256 => Bir.Dependencies[0];
    public string BirStageSha256 => Bir.Digest;
    public override string ToString() => $"{SemanticStageSha256},{BirStageSha256}";

    private static bool Canonical(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static ScalarResumePrefix FromStages(CompilerStageGraph stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        if (stages.Keys.IsDefaultOrEmpty || stages.Keys.Length < 2 ||
            stages.Keys[0] is not { Step: CompilerStep.Semantic, Dependencies.IsDefaultOrEmpty: true, Dependencies.IsDefault: false } root ||
            stages.Keys[1] is not { Step: CompilerStep.Bir, Dependencies.IsDefault: false } bir ||
            bir.Dependencies is not [var parent] || parent != root.Digest ||
            !Canonical(parent) || !Canonical(bir.Digest))
            throw new InvalidDataException("Expected a canonical semantic and BIR stage prefix.");
        return new(bir);
    }

    public static ScalarResumePrefix Parse(string? value)
    {
        if (value is not { Length: 129 } || value[64] != ',' ||
            !Canonical(value[..64]) || !Canonical(value[65..]))
            throw new InvalidDataException("Expected lowercase semantic,BIR stage keys.");
        return new(new(CompilerStep.Bir, value[65..], [value[..64]]));
    }
}

public sealed record HardwareVariantRequest(HardwareScheduleRequest Constraints,
    string ModuleName, string SemanticContract, string SnapshotSha256, HwTargetDescription Target,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string Policy, bool EmitRtl, ScheduleCertificate? Certificate, bool DedicatedForwarding = false, CompilerStep? StopAfter = null);

public sealed record ScheduledValueBinding(string LogicalValueId, string OperationId, string HwirNode,
    ImmutableArray<string> ForwardingRegisters, ScheduleAssignment Assignment, HwSourceOrigin? LogicalOrigin);

public sealed record HardwareVariantResult(CompilerStageGraph Stages,
    ClockedCandidate? Candidate,
    ScheduleCertificate? Certificate, ImmutableArray<ScheduledRootBinding> Roots, ImmutableArray<ScheduledValueBinding> Values)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public CompilerStep? StopAfter { get; internal init; }
    public ClockedCandidate? PartialHwir { get; internal init; }
    public ImmutableArray<ConditionalUnitBinding> ConditionalUnits { get; internal init; } = [];
    public string? CheckpointSha256 { get; internal init; }
    public int? ForwardingRegisters { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public FixedBindingReport? PhysicalBindings { get; internal init; }
    public string? ArchitectureId => Stages.Keys.SingleOrDefault(k => k.Step == CompilerStep.Architecture)?.Digest;
}

/// <summary>Structural preflight only. A null refusal still requires physical lowering.</summary>
public sealed record TemporalChoice(string Opcode, int Issues, string? Refusal);

public sealed record TemporalExploration(ImmutableArray<TemporalChoice> Choices,
    ImmutableArray<(string Opcode, CompilationResult<ClockedCompilationOutcome> Result)> Variants);

public enum HardwareClockedVariantKind { FixedPipeline, Temporal, TransactionFsm }
public sealed record HardwareClockedVariantSelection(HardwareClockedVariantKind Kind, string? TemporalUnit = null);

public sealed record HardwareArchitectureCompilation(CompilationResult<HardwareVariantResult>? Scheduled,
    CompilationResult<ClockedCompilationOutcome>? Clocked);

/// <summary>Selects physical implementations from pinned frontend projections.</summary>
public sealed class HardwareVariantCompiler(HardwareSchedulingStages scheduling,
    HardwareClockedCompilation clocked,
    Func<ScheduleProblemInput, CancellationToken, Task<ScheduleCertificate>>? solve,
    ScheduleStageStore? store = null, string? resumeScheduleSha256 = null,
    string? expectedRequest = null, string? expectedSnapshot = null,
    CompilerStageStore? stageStore = null, string? resumeStageSha256 = null, HardwareMemoryStages? memory = null)
{
    /// <summary>Selects a RAM implementation from one source analysis without resolving the source again.</summary>
    public async Task<CompilationResult<ClockedCompilationOutcome>> CompileRamAsync(HardwareRamAnalysis analysis,
        bool emitRtl, CancellationToken token = default, string? temporalUnit = null, string? retainedBirSha256 = null,
        IRamTransactionState? retainedReference = null)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        token.ThrowIfCancellationRequested();
        Guid run = Guid.NewGuid();
        string requestPin = expectedRequest ?? throw new InvalidOperationException("RAM variants require an admitted request.");
        string snapshotPin = expectedSnapshot ?? throw new InvalidOperationException("RAM variants require an admitted snapshot.");
        HwValidationResult validation = analysis.Validation;
        RamAllocationPlan? allocation = analysis.RetainedAllocation;
        HwValidationResult Refuse(string message) => new(false, null,
            [.. validation.Diagnostics, new("CW-RAM-VARIANT-001", HwDiagnosticSeverity.Error, message)]);
        bool retainedFsm = retainedBirSha256 is { Length: 64 } && retainedBirSha256.All(char.IsAsciiHexDigitLower) &&
            analysis.Fsm is null && validation.Validated?.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm;
        if (validation.Accepted && temporalUnit is not null &&
            (analysis.Fsm?.BirSha256 is null && !retainedFsm || !RamAllocationPlan.SupportsTemporalUnit(temporalUnit)))
            validation = Refuse("Temporal RAM sharing requires an admitted cyclic BIR and an explicit supported opcode.");
        else if (analysis.Fsm is { } fsm)
        {
            if (!validation.Accepted || validation.Validated is not null || memory is null)
                validation = Refuse("Expected one admitted deferred RAM FSM input.");
            else
            {
                try
                {
                    RamMaterialization lowered = await memory.MaterializeFsmAsync(fsm, temporalUnit, token).ConfigureAwait(false);
                    validation = lowered.Validation;
                    allocation = lowered.Allocation;
                    if (validation.Accepted &&
                        validation.Validated?.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.TransactionFsm)
                        validation = Refuse("The RAM FSM strategy returned a different hardware profile.");
                }
                catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
                {
                    token.ThrowIfCancellationRequested();
                    validation = Refuse(ex.Message);
                }
            }
        }
        else if (validation.Accepted &&
            validation.Validated?.Design.Toolchain.HardwareLanguageProfile is not
                (HwClockedProfiles.BoundedRam1R1W or HwClockedProfiles.TransactionFsm))
            validation = Refuse("The RAM variant requires an admitted bounded RAM or FSM candidate.");

        string? bir = analysis.Fsm?.BirSha256 ?? (retainedFsm ? retainedBirSha256 : null);
        IRamTransactionState? reference = analysis.Fsm?.ReferenceState ?? (retainedFsm ? retainedReference : null);
        if (validation.Accepted && validation.Validated?.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm &&
            (allocation is null || allocation.Opcode != temporalUnit || allocation.BirSha256 != bir ||
             reference is null || reference.BirSha256 != bir ||
             validation.Validated.Design.Modules is not [var module] || !RamArchitectureMetrics.MatchesPlan(module, allocation)))
            validation = Refuse("The RAM FSM did not implement the requested shared functional unit.");

        ClockedCompilationOutcome result = await clocked.CompileAsync(new(validation, emitRtl), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // An emitter failure still owns the validated physical state and control mapping.
        ClockedCandidate? candidate = result.Outcome switch
        {
            CompilerOutcome.CandidateOnly => result.Candidate,
            CompilerOutcome.BackendFailed => result.PartialHwir,
            _ => null
        };
        if (bir is not null && candidate is not null)
        {
            try
            {
                HwValidatedDesign design = candidate.OpenDesign();
                HwModule moduleForBinding = design.Design.Modules.Single();
                RamArchitectureMetrics architecture = RamArchitectureMetrics.Read(moduleForBinding, bir, candidate.HwirSha256, temporalUnit);
                result = result with
                {
                    Execution = RamExecutionState.Bind(allocation!, reference!, moduleForBinding),
                    Allocation = allocation,
                    RamArchitecture = architecture,
                    LoopBound = reference is null ? null : RamControlBinding.Bind(reference.LoopBound, design,
                        candidate, requestPin, snapshotPin, architecture, allocation)
                };
            }
            catch (InvalidDataException ex)
            {
                token.ThrowIfCancellationRequested();
                validation = Refuse(ex.Message);
                result = new(null, [.. validation.Diagnostics]);
            }
        }
        token.ThrowIfCancellationRequested();
        return HardwareCompiler.ClockedResult(run, requestPin, snapshotPin, validation, result);
    }


    /// <summary>Compiles one architecture from a previously analyzed graph.</summary>
    public async Task<HardwareArchitectureCompilation> CompileArchitectureAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, HardwareClockedVariantSelection selection, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Kind == HardwareClockedVariantKind.FixedPipeline)
        {
            if (selection.TemporalUnit is not null)
                throw new InvalidDataException("Fixed-pipeline selection cannot specify a temporal unit.");
            return new(await CompileAsync(graph, request, token).ConfigureAwait(false), null);
        }
        return new(null, await CompileScalarClockedVariantAsync(graph, request, selection, token).ConfigureAwait(false));
    }

    /// <summary>SDK-only temporal selections. The Studio v1 inventory stays single-opcode.</summary>
    public static ImmutableArray<string> TemporalSelections => [.. TemporalOpcodes, TemporalAllocation.SharedLogic, TemporalAllocation.SharedArithmetic];

    public static ImmutableArray<string> TemporalOpcodes => TemporalAllocation.SupportedOpcodes;

    public static ImmutableArray<TemporalChoice> DescribeTemporal(HardwareSemanticGraph graph,
        int maximumEnabledEdges, CancellationToken token = default) =>
        DescribeTemporal(graph, maximumEnabledEdges, false, token);

    private static ImmutableArray<TemporalChoice> DescribeTemporal(HardwareSemanticGraph graph,
        int maximumEnabledEdges, bool mixed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(graph);
        token.ThrowIfCancellationRequested();
        if (maximumEnabledEdges < 4 || graph.Sources is not [{ Candidate.Modules: [var module] }])
            throw new InvalidDataException("Temporal exploration requires one scalar root and at least four enabled edges.");
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (HwNode node in module.Nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node is HwOperationNode op && TemporalAllocation.Supports(op.Opcode))
                counts[op.Opcode] = counts.GetValueOrDefault(op.Opcode) + 1;
        }
        if (mixed && counts.TryGetValue("and", out int andCount) && counts.TryGetValue("or", out int orCount))
            counts.Add(TemporalAllocation.SharedLogic, checked(andCount + orCount));
        if (mixed && counts.TryGetValue("add", out int adds) && counts.TryGetValue("sub", out int subs))
            counts.Add(TemporalAllocation.SharedArithmetic, checked(adds + subs));
        return [.. counts.OrderBy(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new TemporalChoice(pair.Key, pair.Value, pair.Value switch
            {
                < 2 => "noSharingOpportunity",
                > 16 => "issueCapacityExceeded",
                _ when pair.Value + 2 > maximumEnabledEdges => "enabledEdgeBoundExceeded",
                _ => null
            }))];
    }

    /// <summary>Collect structural decisions and their actual lowering results from
    /// one scan of the admitted graph. Empty eligibility is a completed refusal.</summary>
    public Task<TemporalExploration> ExploreTemporalReportAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, int maximumEnabledEdges, CancellationToken token = default) =>
        ExploreTemporalCoreAsync(graph, request, maximumEnabledEdges, false, token);

    public Task<TemporalExploration> ExploreMixedTemporalAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, int maximumEnabledEdges, CancellationToken token = default) =>
        ExploreTemporalCoreAsync(graph, request, maximumEnabledEdges, true, token);

    private async Task<TemporalExploration> ExploreTemporalCoreAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, int maximumEnabledEdges, bool mixed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        ImmutableArray<TemporalChoice> choices = DescribeTemporal(graph, maximumEnabledEdges, mixed, token);
        ImmutableArray<(string, CompilationResult<ClockedCompilationOutcome>)>.Builder rows = ImmutableArray.CreateBuilder<(string, CompilationResult<ClockedCompilationOutcome>)>();
        await foreach ((string Opcode, CompilationResult<ClockedCompilationOutcome> Result) row in LowerTemporalAsync(graph, request, choices, token).ConfigureAwait(false))
            rows.Add(row);
        token.ThrowIfCancellationRequested();
        return new(choices, rows.ToImmutable());
    }

    /// <summary>Enumerate single-unit implementations in ascending enabled-edge cost.
    /// The bound includes sampling and commit. Per-opcode refusals remain visible.</summary>
    public async IAsyncEnumerable<(string Opcode, CompilationResult<ClockedCompilationOutcome> Result)>
        ExploreTemporalAsync(HardwareSemanticGraph graph, HardwareVariantRequest request, int maximumEnabledEdges,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(request);
        token.ThrowIfCancellationRequested();
        ImmutableArray<TemporalChoice> choices = DescribeTemporal(graph, maximumEnabledEdges, token);
        if (!choices.Any(choice => choice.Refusal is null))
            throw new InvalidDataException("No repeated supported opcode fits the requested temporal edge bound.");
        await foreach ((string Opcode, CompilationResult<ClockedCompilationOutcome> Result) row in LowerTemporalAsync(graph, request, choices, token).ConfigureAwait(false))
            yield return row;
    }

    private async IAsyncEnumerable<(string Opcode, CompilationResult<ClockedCompilationOutcome> Result)>
        LowerTemporalAsync(HardwareSemanticGraph graph, HardwareVariantRequest request,
            ImmutableArray<TemporalChoice> choices,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        // One private, pre-allocation transaction per enumeration. Each opcode
        // still gets its own freeze, validation, physical implementation and run.
        Task<HwValidationResult>? prepared = null;
        Task<HwValidationResult> Prepare(HwDesign design) => prepared ??=
            scheduling.BuildScalarTransactionAsync(design, request.Constraints, request.ModuleName, false, token);
        foreach (TemporalChoice choice in choices)
        {
            if (choice.Refusal is not null) continue;
            token.ThrowIfCancellationRequested();
            CompilationResult<ClockedCompilationOutcome> result = await CompileScalarClockedVariantAsync(graph, request,
                new(HardwareClockedVariantKind.Temporal, choice.Opcode), token, Prepare).ConfigureAwait(false);
            if ((result.Profile.Candidate ?? result.Profile.PartialHwir) is { } candidate &&
                (candidate.Temporal is not { } plan || plan.Opcode != choice.Opcode ||
                 plan.Bindings.Length != choice.Issues || plan.Timing.LatencyCycles != choice.Issues + 2 ||
                 plan.Timing.InitiationInterval != choice.Issues + 2))
                throw new InvalidDataException("Temporal implementation differs from its selected issue plan.");
            yield return (choice.Opcode, result);
        }
    }

    /// <summary>Uses the canonical scalar projection of the same admitted BIR as fixed scheduling.</summary>
    private async Task<CompilationResult<ClockedCompilationOutcome>> CompileScalarClockedVariantAsync(
        HardwareSemanticGraph graph, HardwareVariantRequest request, HardwareClockedVariantSelection selection,
        CancellationToken token = default, Func<HwDesign, Task<HwValidationResult>>? prepareTemporal = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(selection);
        token.ThrowIfCancellationRequested();
        string requestPin = expectedRequest ?? throw new InvalidOperationException("Clocked variants require an admitted request.");
        string snapshotPin = expectedSnapshot ?? throw new InvalidOperationException("Clocked variants require an admitted snapshot.");
        Guid run = Guid.NewGuid();
        static HwValidationResult Refuse(string message) => new(false, null,
            [new("CW-CLOCKED-VARIANT-001", HwDiagnosticSeverity.Error, message)]);
        HwValidationResult validation;
        if (graph.InputsId != snapshotPin || request.SnapshotSha256 != snapshotPin ||
            request.Constraints is null || request.Constraints.RequestSha256 != requestPin || request.SemanticContract != graph.SemanticContract ||
            request.Policy != "CandidateOnly" || !HardwareBuildSession.IsSha256(request.ProducerImageSha256) ||
            !HardwareBuildSession.IsSha256(request.ProducerSourceSnapshotSha256) ||
            request.Target is null || string.IsNullOrWhiteSpace(request.Target.Name) ||
            string.IsNullOrWhiteSpace(request.Target.Family) || string.IsNullOrWhiteSpace(request.Target.Backend) ||
            request.Target.ToolchainDigest is { } backend && !HardwareBuildSession.IsSha256(backend) ||
            graph.Sources is not [{ Candidate: { } design }] ||
            request.Constraints.AdditionalResults.IsDefaultOrEmpty == false || request.Constraints.PeriodPicoseconds != 0 ||
            request.Constraints.Timing is not { IsDefault: false, Length: 0 } ||
            request.Constraints.Resources is not { IsDefault: false, Length: 0 } ||
            request.Certificate is not null || request.DedicatedForwarding || request.StopAfter is not null ||
            stageStore is not null || store is not null || resumeStageSha256 is not null || resumeScheduleSha256 is not null)
            validation = Refuse("Clocked variants require producer and target pins, one admitted scalar root and clock/reset/enable constraints without a fixed schedule.");
        else if (selection.Kind switch
        {
            HardwareClockedVariantKind.TransactionFsm => selection.TemporalUnit is not null,
            HardwareClockedVariantKind.Temporal => !TemporalAllocation.SupportsSelection(selection.TemporalUnit),
            _ => true
        })
            validation = Refuse("Expected a transaction FSM or an explicitly qualified shared temporal unit.");
        else
        {
            try
            {
                validation = prepareTemporal is not null && selection.Kind == HardwareClockedVariantKind.Temporal
                    ? await prepareTemporal(design).ConfigureAwait(false)
                    : await scheduling.BuildScalarTransactionAsync(design, request.Constraints, request.ModuleName,
                        selection.Kind == HardwareClockedVariantKind.TransactionFsm, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException)
            {
                token.ThrowIfCancellationRequested();
                validation = Refuse(ex.Message);
            }
        }

        ClockedCompilationOutcome outcome = await clocked.CompileAsync(new(validation, request.EmitRtl)
        {
            TemporalUnit = selection.TemporalUnit
        }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return HardwareCompiler.ClockedResult(run, requestPin, snapshotPin, validation, outcome);
    }

    internal sealed record Checkpoint(ScheduleCertificate? Certificate, byte[]? Hwir,
        string[]? Ports, string[]? Nodes, byte[]? Rtl = null, byte[]? Semantic = null,
        byte[]? Architecture = null, string? ArchitectureInputs = null);

    internal static Checkpoint ReadCheckpoint(CompilerStageGraph stages, byte[] payload)
    {
        // RAM graphs can omit Schedule. A fixed scalar checkpoint must carry
        // every preceding stage. Legacy projection-free payloads cannot
        // establish the admitted roots and must never trigger fresh analysis.
        ReadOnlySpan<CompilerStep> sequence = [CompilerStep.Semantic, CompilerStep.Bir,
            CompilerStep.Architecture, CompilerStep.Schedule, CompilerStep.Hwir, CompilerStep.Rtl];
        if (stages.Keys.IsDefaultOrEmpty || stages.Keys.Length < 2 || stages.Keys.Length > sequence.Length)
            throw new InvalidDataException("Invalid fixed scalar stage count.");
        for (int i = 0; i < stages.Keys.Length; i++)
            if (stages.Keys[i].Step != sequence[i])
                throw new InvalidDataException("Missing fixed scalar ancestor stage.");
        Checkpoint state = JsonSerializer.Deserialize<Checkpoint>(payload, CheckpointOptions)
            ?? throw new InvalidDataException("Missing checkpoint payload.");
        CompilerStep last = stages.Keys[^1].Step;
        CompilerStep actual = state.Rtl is not null ? CompilerStep.Rtl
            : state.Hwir is not null ? CompilerStep.Hwir
            : state.Certificate is not null ? CompilerStep.Schedule
            : state.Architecture is not null ? CompilerStep.Architecture
            : CompilerStep.Bir;
        if (last != actual || state.Rtl is { Length: 0 } || state.Hwir is { Length: 0 } ||
            state.Semantic is not { Length: > 0 } || state.Architecture is { Length: 0 } ||
            state.ArchitectureInputs is { } inputs && !HardwareBuildSession.IsSha256(inputs) ||
            state.Certificate is { } certificate && (certificate.Assignments.IsDefaultOrEmpty ||
                certificate.Assignments.Length > 128 || certificate.Assignments.Any(a => a is null)) ||
            state.Hwir is null && (state.Ports is not null || state.Nodes is not null || state.Rtl is not null) ||
            state.Hwir is not null && (state.Certificate is null || state.Ports is null || state.Nodes is null) ||
            (state.Architecture is null) != (state.ArchitectureInputs is null) ||
            last >= CompilerStep.Architecture && state.Architecture is null ||
            !payload.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(state, CheckpointOptions)))
            throw new InvalidDataException("Noncanonical checkpoint or payload inconsistent with its terminal stage.");
        return state;
    }

    private static readonly JsonSerializerOptions CheckpointOptions = new()
    {
        MaxDepth = 12,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    // Retaining a checkpoint currently requires serializing the same immutable prefix
    // several times during one compilation (for example Schedule, HWIR, then RTL).
    // One immutable graph per enumeration. Retain still validates each graph,
    // reopens existing entries and performs workspace authorization per request.
    private readonly CompositionMeasurements compositionMeasurements = new();
    public CompositionMetrics CompositionMetrics => compositionMeasurements.Read();

    private sealed class BatchBir(HardwareSemanticGraph graph, CompositionMeasurements measurements,
        CancellationToken token)
    {
        internal readonly Lazy<byte[]> Semantic = new(() => SemanticCheckpointCodec.Encode(graph, token));
        internal readonly HardwareSemanticGraph.BatchCompositions Prepared = new(measurements);
        internal readonly CompilerStageGraph Prefix = SemanticStages(graph);
        private byte[]? payload;
        private object? payloadGate;
        private bool payloadReady;
        internal byte[] Payload => LazyInitializer.EnsureInitialized(ref payload, ref payloadReady, ref payloadGate,
            () => EncodeBir(Semantic.Value))!;
    }

    private static byte[] EncodeBir(byte[] semantic) => JsonSerializer.SerializeToUtf8Bytes(
        new Checkpoint(null, null, null, null, Semantic: semantic), CheckpointOptions);

    internal static bool SameGraph(CompilerStageGraph left, CompilerStageGraph right) =>
        left.Keys.Length == right.Keys.Length && SamePrefix(left, right, left.Keys.Length);

    private static bool SamePrefix(CompilerStageGraph left, CompilerStageGraph right, int length)
    {
        for (int i = 0; i < length; i++)
        {
            CompilerStageKey a = left.Keys[i];
            CompilerStageKey b = right.Keys[i];
            if (a.Step != b.Step || a.Digest != b.Digest ||
                !a.Dependencies.AsSpan().SequenceEqual(b.Dependencies.AsSpan())) return false;
        }
        return true;
    }

    internal static CompilerStageGraph SemanticStages(HardwareSemanticGraph graph) =>
        new CompilerStageGraph([]).Add(CompilerStep.Semantic, new
        {
            graph.InputsId, SnapshotSha256 = graph.InputsId, graph.SemanticId,
            graph.SemanticContract, graph.Toolchain, Projection = "bounded-roslyn/v1",
            SemanticRevision = 1, Policy = "CandidateOnly"
        }).Add(CompilerStep.Bir, new { graph.BirId, Execution = "pure-straight-line/v1" }, CompilerStep.Semantic);

    internal static void RequirePrefix(CompilerStageGraph current, CompilerStageGraph? retained)
    {
        if (retained is null) return;
        int length = Math.Min(current.Keys.Length, retained.Keys.Length);
        if (!SamePrefix(current, retained, length))
            throw new InvalidDataException("Checkpoint differs from the admitted compilation dependencies or semantic revision. Run fresh without a resume pin.");
    }

    private static HwValidationResult ReopenDesign(Checkpoint checkpoint, CancellationToken token)
    {
        if (checkpoint.Hwir is not { Length: > 0 } bytes || checkpoint.Ports is null || checkpoint.Nodes is null)
            throw new InvalidDataException("Missing HWIR checkpoint contents.");
        CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
        HwDesign design = codec.Deserialize(bytes);
        if (design.Modules is not [var module] || module.Contract is null)
            throw new InvalidDataException("Expected a standalone module in the checkpoint.");
        HwPortContract[] ports = Restore(checkpoint.Ports, module.Ports, p => p.Name);
        HwNode[] nodes = Restore(checkpoint.Nodes, module.Nodes, n => n.Id);
        design = design with { Modules = [module with
        {
            Ports = ports, Nodes = nodes, Contract = module.Contract with { Ports = ports }
        }] };
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design, token);
        if (!validation.Accepted || validation.Validated is null ||
            !bytes.AsSpan().SequenceEqual(codec.Serialize(validation.Validated)))
            throw new InvalidDataException("HWIR checkpoint did not pass canonical validation.");
        return validation;

        static T[] Restore<T>(string[] order, IReadOnlyList<T> rows, Func<T, string> id)
        {
            global::System.Collections.Generic.Dictionary<string, T> byId = rows.ToDictionary(id, StringComparer.Ordinal);
            if (order.Length != rows.Count || order.Distinct(StringComparer.Ordinal).Count() != rows.Count ||
                order.Any(key => key is null || !byId.ContainsKey(key)))
                throw new InvalidDataException("Invalid HWIR checkpoint declaration order.");
            return order.Select(key => byId[key]).ToArray();
        }
    }

    private void ValidateVariant(HardwareSemanticGraph graph, HardwareVariantRequest request, bool discover,
        bool pendingCatalog = false)
    {
        HardwareScheduleRequest c = request.Constraints;
        static bool Name(string s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');
        static bool Bits(string s) => s is { Length: > 0 and <= 64 } && s.All(ch => ch is '0' or '1');
        static bool Pin(string s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigit);
        if (expectedRequest is not null && c.RequestSha256 != expectedRequest ||
            expectedSnapshot is not null && graph.InputsId != expectedSnapshot ||
            !HardwareBuildSession.IsSha256(request.SnapshotSha256) || request.SnapshotSha256 != graph.InputsId ||
            !HardwareBuildSession.IsSha256(c.RequestSha256) ||
            string.IsNullOrWhiteSpace(request.SemanticContract) || request.SemanticContract != graph.SemanticContract ||
            string.IsNullOrWhiteSpace(request.ModuleName) ||
            request.Target is null || string.IsNullOrWhiteSpace(request.Target.Name) ||
            string.IsNullOrWhiteSpace(request.Target.Family) || string.IsNullOrWhiteSpace(request.Target.Backend) ||
            request.Target.ToolchainDigest is { } backend && !Pin(backend) ||
            !Pin(request.ProducerImageSha256) || !Pin(request.ProducerSourceSnapshotSha256) ||
            request.Policy != "CandidateOnly" || c.Timing.IsDefault || c.Resources.IsDefault ||
            c.Timing.IsEmpty != pendingCatalog || c.Resources.IsEmpty != pendingCatalog ||
            c.Timing.Length > 128 || c.Resources.Length > 32 || c.AdditionalResults.IsDefault ||
            c.AdditionalResults.Length > 15 || c.Timing.Any(t => t is null) || c.Resources.Any(r => r is null) ||
            c.AdditionalResults.Any(r => r is null || !Name(r.OutputPort) || !Bits(r.ResetBits)) ||
            !graph.Roots.Skip(1).SequenceEqual(c.AdditionalResults.Select(r => r.RootId), StringComparer.Ordinal) ||
            request.Certificate is { } supplied && (!Pin(supplied.ProblemDigest) ||
                supplied.Assignments.IsDefaultOrEmpty || supplied.Assignments.Length > 128 ||
                supplied.Assignments.Any(a => a is null)) ||
            !Name(request.ModuleName) || !Name(c.ClockPort) || !Name(c.ResetPort) || !Name(c.EnablePort) ||
            !Bits(c.OutputResetBits) || c.PeriodPicoseconds <= 0 ||
            request.StopAfter is not (null or CompilerStep.Bir or CompilerStep.Architecture or
                CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl) ||
            request.StopAfter == CompilerStep.Rtl && !request.EmitRtl ||
            request.StopAfter is not (CompilerStep.Bir or CompilerStep.Architecture) &&
                !discover && request.Certificate is null && solve is null && resumeScheduleSha256 is null && resumeStageSha256 is null ||
            request.Certificate is not null && solve is not null ||
            resumeStageSha256 is not null && (stageStore is null || !Pin(resumeStageSha256) ||
                resumeScheduleSha256 is not null) ||
            resumeScheduleSha256 is not null && (store is null || solve is not null || request.Certificate is not null ||
                !Pin(resumeScheduleSha256) || request.StopAfter is CompilerStep.Bir or CompilerStep.Architecture))
            throw new InvalidDataException("Expected pinned inputs, complete variant context and one schedule source.");
        if (discover && (stageStore is null || resumeStageSha256 is not null || resumeScheduleSha256 is not null))
            throw new InvalidDataException("Compatible discovery requires a stage store and no explicit resume pin.");
    }

    public IAsyncEnumerable<CompilationResult<HardwareVariantResult>> CompileVariantsAsync(
        HardwareSemanticGraph graph, ImmutableArray<HardwareVariantRequest> variants,
        CancellationToken token = default) => CompileVariantBatchAsync(graph, variants, 1, token);

    /// <summary>Preflight every variant, then run bounded groups in input order.
    /// Concurrent execution requires a concurrency-safe scheduler, emitter and
    /// checkpoint callbacks. External solving and the separate schedule store
    /// retain their serial ownership contract. Each result owns its invocation.</summary>
    public IAsyncEnumerable<CompilationResult<HardwareVariantResult>> CompileVariantBatchAsync(
        HardwareSemanticGraph graph, ImmutableArray<HardwareVariantRequest> variants, int maximumConcurrency,
        CancellationToken token = default) =>
        CompileBatchCoreAsync(graph, variants, default, maximumConcurrency, token);

    /// <summary>Bind each variant's target once, serially, before batch preflight or any solver work.</summary>
    public IAsyncEnumerable<CompilationResult<HardwareVariantResult>> CompileVariantBatchWithCatalogAsync(
        HardwareSemanticGraph graph,
        ImmutableArray<(HardwareVariantRequest Request, IScheduleAllocationCatalog Catalog)> variants,
        int maximumConcurrency, CancellationToken token = default) =>
        CompileBatchCoreAsync(graph, default, variants, maximumConcurrency, token);

    private async IAsyncEnumerable<CompilationResult<HardwareVariantResult>> CompileBatchCoreAsync(
        HardwareSemanticGraph graph, ImmutableArray<HardwareVariantRequest> variants,
        ImmutableArray<(HardwareVariantRequest Request, IScheduleAllocationCatalog Catalog)> catalogVariants,
        int maximumConcurrency,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (maximumConcurrency is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(maximumConcurrency));
        if (maximumConcurrency > 1 && (solve is not null || store is not null))
            throw new InvalidDataException("Parallel variants require supplied certificates or stage checkpoints and no separate schedule store.");
        token.ThrowIfCancellationRequested();
        if (!catalogVariants.IsDefault)
        {
            if (catalogVariants.Length is < 1 or > 64)
                throw new InvalidDataException("A catalog batch requires between one and 64 variants.");
            // Validate every envelope before exposing even the first projection.
            foreach (var (request, catalog) in catalogVariants)
            {
                token.ThrowIfCancellationRequested();
                if (request?.Constraints is null || catalog is null)
                    throw new InvalidDataException("Missing variant, schedule constraints or allocation catalog.");
                ValidateVariant(graph, request, discover: false, pendingCatalog: true);
            }
            var bound = ImmutableArray.CreateBuilder<HardwareVariantRequest>(catalogVariants.Length);
            foreach (var (request, catalog) in catalogVariants)
            {
                var constraints = BindCatalog(graph, request.Constraints, catalog, token);
                bound.Add(request with { Constraints = constraints });
            }
            variants = bound.MoveToImmutable();
        }
        if (variants.IsDefaultOrEmpty || variants.Length > 64)
            throw new InvalidDataException("A variant set requires between one and 64 variants.");
        foreach (HardwareVariantRequest request in variants)
        {
            token.ThrowIfCancellationRequested();
            if (request?.Constraints is null)
                throw new InvalidDataException("Missing variant or schedule constraints.");
            ValidateVariant(graph, request, discover: false);
        }
        // Check all supplied problems and certificates before the first store
        // write or yield. Solver results are checked when the solver returns.
        BatchBir semantic = new BatchBir(graph, compositionMeasurements, token);
        CompilerStageKey bir = semantic.Prefix.Keys[^1];
        foreach (HardwareVariantRequest request in variants)
        {
            token.ThrowIfCancellationRequested();
            if (request.StopAfter == CompilerStep.Bir) continue;
            PreparedHardwareSchedule prepared = await graph.PrepareAsync(scheduling, request.Constraints, bir, token, semantic.Prepared).ConfigureAwait(false);
            if (request.Certificate is { } supplied)
                FixedPipelinePlan.ValidateSchedule(prepared.Problem, supplied, token);
        }
        // One batch owns the immutable semantic payload. Each variant still admits
        // its own constraints, verifies certificates and retains its own stage pins.
        for (int first = 0; first < variants.Length; first += maximumConcurrency)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(maximumConcurrency, variants.Length - first);
            if (count == 1)
            {
                yield return await CompileCoreAsync(graph, variants[first], semantic, token).ConfigureAwait(false);
                continue;
            }

            // Drain the group before yielding so disposal never abandons work
            // against a caller-owned scheduler or workspace lease.
            Task<CompilationResult<HardwareVariantResult>>[] group = new Task<CompilationResult<HardwareVariantResult>>[count];
            for (int offset = 0; offset < count; offset++)
                group[offset] = CompileCoreAsync(graph, variants[first + offset], semantic, token);
            foreach (CompilationResult<HardwareVariantResult>? result in await Task.WhenAll(group).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                yield return result;
            }
        }
    }

    public Task<CompilationResult<HardwareVariantResult>> CompileAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, CancellationToken token = default) =>
        CompileCoreAsync(graph, request, null, token);

    /// <summary>Derives all scheduling rows from the admitted roots before normal validation and checkpoint lookup.</summary>
    public Task<CompilationResult<HardwareVariantResult>> CompileWithCatalogAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, IScheduleAllocationCatalog catalog, CancellationToken token = default) =>
        CompileCoreAsync(graph, request, null, token, catalog: catalog ?? throw new ArgumentNullException(nameof(catalog)));

    private static HardwareScheduleRequest BindCatalog(HardwareSemanticGraph graph, HardwareScheduleRequest constraints,
        IScheduleAllocationCatalog catalog, CancellationToken token)
    {
        if (graph.Sources.IsDefaultOrEmpty || graph.Sources.Length > 16)
            throw new InvalidDataException("Catalog scheduling requires one to sixteen admitted roots.");

        var timing = new SortedDictionary<string, ScheduleOperationTimingBinding>(StringComparer.Ordinal);
        var resources = new SortedDictionary<string, ScheduleResourceCapacity>(StringComparer.Ordinal);
        foreach (var source in graph.Sources)
        {
            token.ThrowIfCancellationRequested();
            if (source is not { Projection: { } projection, Refusal: null })
                throw new InvalidDataException("Catalog scheduling requires an admitted projection for each root.");
            // A provider must not be able to mutate lists backing the admitted graph.
            var rows = catalog.BindForAllocation(projection with
            {
                Operations = projection.Operations.Select(op => op with
                    { OperandValueIds = op.OperandValueIds.ToImmutableArray() }).ToImmutableArray(),
                InputValueIds = projection.InputValueIds.ToImmutableArray(),
                ReturnValueIds = projection.ReturnValueIds.ToImmutableArray(),
                InputArgumentOrdinals = projection.InputArgumentOrdinals.ToImmutableDictionary(StringComparer.Ordinal)
            });
            if (rows is null || !rows.Accepted || rows.TimingBindings.IsDefaultOrEmpty ||
                rows.TimingBindings.Length > 128 || rows.Resources.IsDefaultOrEmpty || rows.Resources.Length > 32)
                throw new InvalidDataException(rows?.Refusal ?? "Missing or oversized allocation catalog rows.");
            // Validate each root in isolation before merging. Otherwise a row
            // from another root could hide missing timing, even on a BIR stop.
            var checkedRoot = ScheduleProblemBuilder.BuildStraightLinePure(projection,
                constraints.ClockPort, constraints.PeriodPicoseconds, rows.TimingBindings, rows.Resources);
            if (!checkedRoot.Accepted)
                throw new InvalidDataException(checkedRoot.Refusal ?? "Invalid catalog projection.");
            var localResources = rows.Resources.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var row in rows.Resources)
            {
                if (resources.TryGetValue(row.Id, out var previous) && previous != row)
                    throw new InvalidDataException("Conflicting catalog resource.");
                resources[row.Id] = row;
            }
            foreach (var row in rows.TimingBindings)
            {
                if (row.RequiredResourceId is not { } pool || !localResources.Contains(pool) ||
                    timing.TryGetValue(row.Signature, out var previous) && previous != row)
                    throw new InvalidDataException("Unbound or conflicting catalog timing.");
                timing[row.Signature] = row;
            }
        }
        return constraints with { Timing = [.. timing.Values], Resources = [.. resources.Values] };
    }

    /// <summary>Discover the deepest compatible ancestor through HWIR. Explicit
    /// solvers always run. A supplied certificate restricts matches to that exact
    /// schedule. Without either source a unique retained schedule is required.</summary>
    public Task<CompilationResult<HardwareVariantResult>> CompileCompatibleAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, CancellationToken token = default) =>
        CompileCoreAsync(graph, request, null, token, discover: true);

    /// <summary>Discover compatible checkpoints only after resolving the target catalog.</summary>
    public Task<CompilationResult<HardwareVariantResult>> CompileCompatibleWithCatalogAsync(
        HardwareSemanticGraph graph, HardwareVariantRequest request, IScheduleAllocationCatalog catalog,
        CancellationToken token = default) =>
        CompileCoreAsync(graph, request, null, token, discover: true,
            catalog: catalog ?? throw new ArgumentNullException(nameof(catalog)));

    private async Task<CompilationResult<HardwareVariantResult>> CompileCoreAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, BatchBir? batchSemantic, CancellationToken token, bool discover = false,
        IScheduleAllocationCatalog? catalog = null)
    {
        token.ThrowIfCancellationRequested();
        Guid invocation = Guid.NewGuid();
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Constraints);
        HardwareScheduleRequest c = request.Constraints;
        CompilerStageGraph stages = new CompilerStageGraph([]);
        string? checkpointPin = null;
        CompilationResult<HardwareVariantResult> Refused(IEnumerable<HwDiagnostic> errors) =>
            new CompilationResult<HardwareVariantResult>(invocation, c.RequestSha256, graph.InputsId, null, CompilerOutcome.Refused, [.. errors],
                Status(stages, refused: true), [], null, new(stages, null, null, [], [])
                { StopAfter = request.StopAfter, CheckpointSha256 = checkpointPin }).BindResult();
        CompilationResult<HardwareVariantResult> Partial(ScheduleCertificate? certificate = null,
            ImmutableArray<ScheduledRootBinding> roots = default, ImmutableArray<ConditionalUnitBinding> units = default,
            FixedBindingReport? bindings = null) =>
            new CompilationResult<HardwareVariantResult>(invocation, c.RequestSha256, graph.InputsId, null, CompilerOutcome.CandidateOnly, [],
                Status(stages, refused: false), [], null, new(stages, null, certificate, roots.IsDefault ? [] : roots, []) { StopAfter = request.StopAfter, ConditionalUnits = units.IsDefault ? [] : units, CheckpointSha256 = checkpointPin, PhysicalBindings = bindings }).BindResult();
        try
        {
            if (catalog is not null)
            {
                ValidateVariant(graph, request, discover, pendingCatalog: true);
                c = BindCatalog(graph, c, catalog, token);
                request = request with { Constraints = c };
            }
            if (batchSemantic is null) ValidateVariant(graph, request, discover);
            stages = batchSemantic?.Prefix ?? SemanticStages(graph);

            HwSequentialClockIntent clock = new HwSequentialClockIntent(request.ModuleName, c.ClockPort, HwClockEdge.Rising,
                new(c.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, c.OutputResetBits), c.EnablePort, null);
            string ArchitectureInputs() => CompilerStageGraph.Hash("architecture-checkpoint-inputs/v1",
                new { Bir = stages.Keys[^1].Digest, graph.ImplementationId, request.Target,
                    request.DedicatedForwarding, Clock = clock, Constraints = c });
            string? architectureInputs = null;
            CompilerStageGraph? prior = null;
            Checkpoint? checkpoint = null;
            if (resumeStageSha256 is not null)
            {
                if (graph.Resume is { } restored && restored.Digest == resumeStageSha256 &&
                    ReferenceEquals(restored.StoreIdentity, stageStore!.InstanceIdentity))
                {
                    if (stageStore.RequireRetainedOwnership)
                        stageStore.RecheckAddress(resumeStageSha256, token);
                    (prior, checkpoint) = (restored.Stages, restored.Payload);
                }
                else
                {
                    (CompilerStageGraph Graph, byte[] Payload) opened = stageStore!.Open(resumeStageSha256, token);
                    prior = opened.Graph;
                    checkpoint = ReadCheckpoint(prior, opened.Payload);
                    // An independently analyzed graph has not passed the retained-root
                    // checks in HardwareCompiler.AnalyzeAsync. Match the complete root
                    // bindings, projection and design before reusing a descendant.
                    if (checkpoint.Semantic is { } stored &&
                        !stored.AsSpan().SequenceEqual(batchSemantic?.Semantic.Value ?? SemanticCheckpointCodec.Encode(graph, token)))
                        throw new InvalidDataException("Checkpoint semantic payload differs from the admitted roots.");
                }
                RequirePrefix(stages, prior);
                if (checkpoint.Certificate is not null && (solve is not null || request.Certificate is not null))
                    throw new InvalidDataException("A scheduled checkpoint already supplies its schedule.");
            }
            CompilerStageGraph WithRtlStage(CompilerStageGraph parent, string? digest) =>
                parent.Add(CompilerStep.Rtl, new { RtlSha256 = digest, request.Target, graph.Toolchain,
                    request.ProducerImageSha256, request.ProducerSourceSnapshotSha256 }, CompilerStep.Hwir);

            byte[]? admitted = null;
            if (discover)
            {
                CompilerStep terminal = request.StopAfter switch
                {
                    CompilerStep.Bir => CompilerStep.Bir,
                    CompilerStep.Architecture => CompilerStep.Architecture,
                    _ when solve is not null => CompilerStep.Architecture,
                    CompilerStep.Schedule => CompilerStep.Schedule,
                    CompilerStep.Rtl when request.EmitRtl && stageStore is
                        { RequireRetainedOwnership: true, RenewRunLease: not null } => CompilerStep.Rtl,
                    _ => CompilerStep.Hwir
                };
                HashSet<CompilerStep> seen = new HashSet<CompilerStep>();
                foreach ((string Address, CompilerStageGraph Graph, byte[] Payload) entry in stageStore!.Discover(stages, terminal, token))
                {
                    token.ThrowIfCancellationRequested();
                    Checkpoint ancestor = ReadCheckpoint(entry.Graph, entry.Payload);
                    CompilerStep step = entry.Graph.Keys[^1].Step;
                    if (step != CompilerStep.Bir && ancestor.ArchitectureInputs != (architectureInputs ??= ArchitectureInputs()))
                        continue;
                    if (step >= CompilerStep.Schedule)
                    {
                        if (ancestor.Certificate is not { } retained)
                            throw new InvalidDataException("Malformed discovered schedule.");
                        if (request.Certificate is { } supplied &&
                            (supplied.ProblemDigest != retained.ProblemDigest || supplied.Assignments.IsDefault ||
                             !supplied.Assignments.SequenceEqual(retained.Assignments))) continue;
                    }
                    if (step == CompilerStep.Rtl)
                    {
                        // Ignore unrelated emitter revisions before counting matching
                        // terminals. A second exact match remains an ambiguity.
                        CompilerStageGraph parent = new CompilerStageGraph(entry.Graph.Keys.RemoveAt(entry.Graph.Keys.Length - 1));
                        string digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(ancestor.Rtl!));
                        token.ThrowIfCancellationRequested();
                        if (!SameGraph(entry.Graph, WithRtlStage(parent, digest))) continue;
                    }
                    admitted ??= SemanticCheckpointCodec.Encode(graph, token);
                    if (ancestor.Semantic is null || !ancestor.Semantic.AsSpan().SequenceEqual(admitted))
                        throw new InvalidDataException("Discovered checkpoint differs from the admitted scalar roots.");
                    if (!seen.Add(step))
                        throw new InvalidDataException("Ambiguous workspace ancestor. Supply an exact checkpoint.");
                    // A deeper checkpoint cannot resolve conflicting ancestors.
                    // Compare both the common keys and their embedded payloads
                    // before replacing the current best, in either discovery order.
                    RequirePrefix(entry.Graph, prior);
                    if (checkpoint?.Architecture is { } previous && ancestor.Architecture is { } next &&
                        !previous.AsSpan().SequenceEqual(next))
                        throw new InvalidDataException("Conflicting architecture payloads for the same scalar inputs.");
                    if (checkpoint?.Hwir is { } previousHwir && ancestor.Hwir is { } nextHwir &&
                        (!previousHwir.AsSpan().SequenceEqual(nextHwir) ||
                         !checkpoint.Ports!.SequenceEqual(ancestor.Ports!, StringComparer.Ordinal) ||
                         !checkpoint.Nodes!.SequenceEqual(ancestor.Nodes!, StringComparer.Ordinal)))
                        throw new InvalidDataException("Conflicting HWIR payloads for the same scalar schedule.");
                    if (checkpoint?.Certificate is { } priorSchedule && ancestor.Certificate is { } nextSchedule &&
                        (priorSchedule.ProblemDigest != nextSchedule.ProblemDigest ||
                         !priorSchedule.Assignments.SequenceEqual(nextSchedule.Assignments)))
                        throw new InvalidDataException("Multiple schedules match. Supply a certificate or exact checkpoint.");
                    if (prior is null || step > prior.Keys[^1].Step)
                        (prior, checkpoint, checkpointPin) = (entry.Graph, ancestor, entry.Address);
                }
            }
            Action<CancellationToken>? renew = stageStore?.RequireRetainedOwnership == true && prior is not null
                ? stageStore.RenewRunLease : null;
            renew?.Invoke(token);
            // Only reuse an authoritative manifest at its exact terminal stage.
            // A deeper resume still needs a distinct manifest for an earlier stop.
            bool ReuseTerminal(CompilerStep step)
            {
                if (renew is null || prior is null ||
                    prior.Keys[^1].Step != step || checkpoint?.Semantic is null ||
                    step != CompilerStep.Bir && checkpoint.Architecture is null ||
                    !SameGraph(stages, prior)) return false;
                token.ThrowIfCancellationRequested();
                checkpointPin = resumeStageSha256 ?? checkpointPin;
                return checkpointPin is not null;
            }
            byte[]? semantic = checkpoint?.Semantic ?? admitted;
            if (stageStore is not null)
            {
                semantic ??= batchSemantic?.Semantic.Value ?? SemanticCheckpointCodec.Encode(graph, token);
                if (prior is null || request.StopAfter == CompilerStep.Bir && !ReuseTerminal(CompilerStep.Bir))
                    checkpointPin = stageStore.Retain(stages, batchSemantic is not null && checkpoint is null ? batchSemantic.Payload : EncodeBir(semantic), token);
            }
            if (request.StopAfter == CompilerStep.Bir) return Partial();

            architectureInputs ??= ArchitectureInputs();
            if (checkpoint?.ArchitectureInputs is { } pinnedInputs && pinnedInputs != architectureInputs)
                throw new InvalidDataException("Checkpoint architecture differs from the current constraints or target.");
            PreparedHardwareSchedule prepared = await graph.PrepareAsync(scheduling, c, stages.Keys[^1], token,
                batchSemantic?.Prepared, batchSemantic is null ? compositionMeasurements : null).ConfigureAwait(false);
            if (checkpoint?.Architecture is { } retainedArchitecture)
            {
                // A canonical, internally consistent schedule problem can still belong
                // to another root set. Recompose from the admitted projections once.
                prepared = ArchitectureCheckpointCodec.Reopen(retainedArchitecture, prepared, token);
            }
            byte[]? architecture = checkpoint?.Architecture;
            if (stageStore is not null)
            {
                token.ThrowIfCancellationRequested();
                architecture ??= ArchitectureCheckpointCodec.Encode(prepared, token);
                token.ThrowIfCancellationRequested();
            }
            stages = stages.Add(CompilerStep.Architecture, new { request.Target, graph.ImplementationId, Model = HwClockedProfiles.FixedPipeline,
                Clock = clock, request.DedicatedForwarding, Sharing = "exact-same-cycle/v1", prepared.ConditionalUnits, c.PeriodPicoseconds,
                Timing = c.Timing.OrderBy(t => t.Signature, StringComparer.Ordinal),
                Resources = c.Resources.OrderBy(r => r.Id, StringComparer.Ordinal),
                c.AdditionalResults, prepared.Roots },
                CompilerStep.Bir);
            RequirePrefix(stages, prior);
            if (stageStore is not null && (checkpoint?.Architecture is null || request.StopAfter == CompilerStep.Architecture && !ReuseTerminal(CompilerStep.Architecture)))
                checkpointPin = stageStore.Retain(stages, JsonSerializer.SerializeToUtf8Bytes(
                    new Checkpoint(null, null, null, null, Semantic: semantic, Architecture: architecture,
                        ArchitectureInputs: architectureInputs), CheckpointOptions), token);
            if (request.StopAfter == CompilerStep.Architecture)
                return Partial(roots: prepared.Roots, units: prepared.ConditionalUnits);
            CompilerStageKey bir = stages.Keys.Single(k => k.Step == CompilerStep.Bir);
            string problemDigest = prepared.Problem.ComputeDigest(token);
            ScheduleCertificate? certificate = checkpoint?.Certificate ?? request.Certificate;
            if (certificate is null && resumeScheduleSha256 is not null)
                certificate = store!.Open(resumeScheduleSha256, bir.Digest, problemDigest, token);
            if (certificate is null && solve is not null)
                certificate = await solve(prepared.Problem, token).ConfigureAwait(false);

            if (discover && certificate is null)
                throw new InvalidDataException("No compatible schedule retained. Supply a certificate or solver.");
            if (certificate is null || certificate.Assignments.IsDefaultOrEmpty ||
                certificate.Assignments.Length > 128 || certificate.Assignments.Any(a => a is null))
                throw new InvalidDataException("Missing or oversized schedule certificate.");
            token.ThrowIfCancellationRequested();
            FixedPipelinePlan plan = FixedPipelinePlan.Build(prepared.Design.Modules.Single(), prepared.Projection,
                prepared.Problem, certificate, clock, new(prepared.Names, StringComparer.Ordinal), token, prepared.Resets, request.DedicatedForwarding);
            // Allocation affects materialization, not the feasibility of an unchanged problem.
            stages = stages.Add(CompilerStep.Schedule, new { problemDigest, request.Target,
                Model = "fixed-II1/v1", certificate.Assignments }, CompilerStep.Bir);
            CompilerStageKey scheduleKey = stages.Keys[^1];
            if (resumeScheduleSha256 is not null && resumeScheduleSha256 != scheduleKey.Digest)
                throw new InvalidDataException("Reopened schedule belongs to another dependency graph.");
            RequirePrefix(stages, prior);
            if (store is not null && resumeScheduleSha256 is null && checkpoint?.Certificate is null)
                store.Retain(scheduleKey, certificate, token);
            if (stageStore is not null && !ReuseTerminal(CompilerStep.Schedule) &&
                (checkpoint?.Hwir is null || request.StopAfter == CompilerStep.Schedule))
                checkpointPin = stageStore.Retain(stages, JsonSerializer.SerializeToUtf8Bytes(
                    new Checkpoint(certificate, null, null, null, Semantic: semantic, Architecture: architecture,
                        ArchitectureInputs: architectureInputs), CheckpointOptions), token);
            FixedBindingReport physicalBindings = plan.DescribeBindings(stages, prepared.Projection, prepared.Problem,
                certificate, clock, request.DedicatedForwarding, token) with
            {
                Roots = HardwareSchedulingStages.DescribeRoots(graph, prepared, plan, token),
                ConditionalUnits = prepared.ConditionalUnits,
                AdmittedBirSha256 = graph.BirId
            };
            if (request.StopAfter == CompilerStep.Schedule)
                return Partial(certificate, prepared.Roots, prepared.ConditionalUnits, physicalBindings);
            string materialization = CompilerStageGraph.Hash("fixed-materialization/v1", new
            {
                Architecture = stages.Keys.Single(k => k.Step == CompilerStep.Architecture).Digest,
                Schedule = scheduleKey.Digest
            });
            ClockedCandidate? cached = graph.FindMaterialization(materialization);
            // Only admitted, privately owned HWIR is cached. The clocked stage revalidates
            // it on every use and invokes the current emitter independently.
            HwValidatedDesign? reopened = cached?.OpenDesign();
            HwValidationResult validation = reopened is null
                ? FixedPipelinePlan.Emit(plan, prepared.Design, clock, request.SemanticContract, false, token)
                : new HwValidationResult(true, reopened, reopened.Diagnostics);
            if (checkpoint?.Hwir is not null)
            {
                HwValidationResult retained = ReopenDesign(checkpoint, token);
                if (!validation.Accepted || validation.Validated is not { } expected ||
                    retained.Validated?.CanonicalDigest != expected.CanonicalDigest ||
                    expected.Design.Modules is not [var module] ||
                    !module.Ports.Select(port => port.Name).SequenceEqual(checkpoint.Ports!, StringComparer.Ordinal) ||
                    !module.Nodes.Select(node => node.Id).SequenceEqual(checkpoint.Nodes!, StringComparer.Ordinal))
                    throw new InvalidDataException("Retained HWIR wiring or declaration order differs from the scheduled plan.");
                validation = retained;
            }
            ClockedCompilationOutcome compiled = await clocked.CompileAsync(new(validation, false), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (compiled.Candidate is not { } candidate) return Refused(compiled.Diagnostics);
            // Validate the report against the exact frozen candidate before RTL emission or
            // publication. The same check applies to cached and checkpoint-reopened HWIR.
            HwDesign materializedDesign = candidate.OpenDesign().Design;
            plan.ValidateMaterialization(materializedDesign, physicalBindings, prepared, certificate, clock,
                request.SemanticContract, token);
            physicalBindings = physicalBindings with
            {
                HwirSha256 = candidate.HwirSha256,
                InstancePathId = "instance-path:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new[] { materializedDesign.TopModule })))
            };
            stages = stages.Add(CompilerStep.Hwir, new { candidate.HwirSha256, plan.LatencyCycles }, CompilerStep.Architecture, CompilerStep.Schedule);
            RequirePrefix(stages, prior);
            graph.RememberMaterialization(materialization, candidate, token);
            CompilerStageGraph RtlGraph(ClockedCandidate result) => WithRtlStage(stages, result.RtlSha256);
            bool emit = request.EmitRtl && request.StopAfter != CompilerStep.Hwir;
            // Content addressing alone cannot attest an emission. Unowned
            // checkpoints may supply validated HWIR, never executable RTL bytes.
            ClockedCandidate? retainedRtl = emit && renew is not null &&
                checkpoint is { Semantic: not null, Architecture: not null, Rtl: { Length: > 0 } bytes }
                ? candidate.WithRtl(bytes) : null;
            CompilerStageGraph? retainedGraph = retainedRtl is null ? null : RtlGraph(retainedRtl);
            if (retainedGraph is not null && !SameGraph(retainedGraph, prior!)) retainedGraph = null;
            Checkpoint? hwirCheckpoint = null;
            if (checkpoint?.Hwir is not null && renew is not null &&
                (prior?.Keys[^1].Step == CompilerStep.Hwir || retainedGraph is not null) &&
                checkpoint.Semantic is not null && checkpoint.Architecture is not null)
            {
                // ReopenDesign and the complete stage prefix were checked above.
                // Keep the original manifest pin and reuse its private wire payload.
                checkpointPin ??= resumeStageSha256;
                hwirCheckpoint = checkpoint;
            }
            else if (stageStore is not null)
            {
                HwModule module = materializedDesign.Modules.Single();
                hwirCheckpoint = new(certificate, candidate.CopyHwir(), module.Ports.Select(p => p.Name).ToArray(),
                    module.Nodes.Select(n => n.Id).ToArray(), Semantic: semantic, Architecture: architecture,
                    ArchitectureInputs: architectureInputs);
                checkpointPin = stageStore.Retain(stages, JsonSerializer.SerializeToUtf8Bytes(
                    hwirCheckpoint, CheckpointOptions), token);
            }

            if (emit)
            {
                if (retainedGraph is not null && retainedRtl is not null)
                    candidate = retainedRtl;
                else
                {
                    compiled = await clocked.EmitAsync(candidate, token).ConfigureAwait(false);
                    if (compiled.Candidate is not null)
                        candidate = compiled.Candidate;
                    else if (compiled.Outcome == CompilerOutcome.BackendFailed &&
                        compiled.PartialHwir is { RtlSha256: null } partial && partial.HwirSha256 == candidate.HwirSha256)
                        candidate = partial;
                    else return Refused(compiled.Diagnostics);
                }
                if (candidate.RtlSha256 is not null)
                {
                    stages = retainedGraph ?? RtlGraph(candidate);
                    if (stageStore is not null && !ReuseTerminal(CompilerStep.Rtl))
                        checkpointPin = stageStore.Retain(stages, JsonSerializer.SerializeToUtf8Bytes(
                            hwirCheckpoint! with { Rtl = candidate.CopyRtl() }, CheckpointOptions), token);
                }
            }
            Dictionary<string, ScheduleAssignment> assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
            ILookup<string, PipelineRegister> registers = plan.Registers.ToLookup(r => r.SourceValue, StringComparer.Ordinal);
            Dictionary<string, HwSourceOrigin?> origins = prepared.Design.Modules.Single().Nodes.ToDictionary(n => n.Id, n => n.Origin, StringComparer.Ordinal);
            ImmutableArray<ScheduledValueBinding> values = prepared.Projection.Operations.Select(op => new ScheduledValueBinding(
                CompilerStageGraph.Hash("logical-value", new { graph.BirId, op.ResultValueId }),
                op.OperationId, plan.PhysicalNode(op.ResultValueId),
                [.. registers[plan.PhysicalNode(op.ResultValueId)].OrderBy(r => r.Boundary).Select(r => r.Register.Id)],
                assignments[op.OperationId], origins[op.ResultValueId])).ToImmutableArray();
            ImmutableArray<CompilerArtifact>.Builder artifacts = ImmutableArray.CreateBuilder<CompilerArtifact>();
            artifacts.Add(new("transition-design", "HardwareIr", "transition.hwir.json",
                candidate.HwirLength, candidate.HwirSha256));
            if (candidate.RtlSha256 is { } rtl)
                artifacts.Add(new("transition-rtl", "SystemVerilog", "transition.sv", candidate.RtlLength, rtl));
            return new CompilationResult<HardwareVariantResult>(invocation, c.RequestSha256, graph.InputsId, candidate.HwirSha256,
                compiled.Outcome, compiled.Diagnostics, Status(stages, refused: false, backendFailed: compiled.Outcome == CompilerOutcome.BackendFailed),
                artifacts.ToImmutable(), null, new(stages, compiled.Outcome == CompilerOutcome.CandidateOnly ? candidate : null,
                    certificate, prepared.Roots, values)
                {
                    StopAfter = request.StopAfter, PartialHwir = compiled.PartialHwir, ForwardingRegisters = plan.Registers.Length, PhysicalBindings = physicalBindings,
                    ConditionalUnits = prepared.ConditionalUnits, CheckpointSha256 = checkpointPin
                }).BindResult();
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
            or JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return Refused([new("HWI0304", HwDiagnosticSeverity.Error, error.Message)]);
        }
    }

    private static ImmutableArray<CompilationStageRecord> Status(CompilerStageGraph stages, bool refused, bool backendFailed = false) =>
        [.. Enum.GetValues<CompilationStage>().Select(stage =>
        {
            CompilationStageStatus status = stage switch
            {
                CompilationStage.SourceAdmission or CompilationStage.SymbolResolution => CompilationStageStatus.Completed,
                CompilationStage.HardwareIrValidation when backendFailed || stages.Keys.Any(k => k.Step == CompilerStep.Hwir)
                    => CompilationStageStatus.Completed,
                CompilationStage.HardwareIrValidation when refused && stages.Keys.Any(k => k.Step == CompilerStep.Schedule)
                    => CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when backendFailed => CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when stages.Keys.Any(k => k.Step == CompilerStep.Rtl)
                    => CompilationStageStatus.Completed,
                _ => CompilationStageStatus.NotRun
            };
            return new CompilationStageRecord(stage, status, backendFailed && stage == CompilationStage.RtlEmission
                ? "RTL emission failed. Validated HWIR is available for inspection only." : status == CompilationStageStatus.NotRun
                ? "No claim for this stage." : "Scheduled candidate only.");
        })];
}
