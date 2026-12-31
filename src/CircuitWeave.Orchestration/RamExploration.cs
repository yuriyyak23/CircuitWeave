using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Physical use per independent register bank. Writes are parallel at commit.</summary>
public sealed record RamBankReservations(int Bank, string Target, int ReadPorts, int WritePorts,
    int ReadCaptures, int PeakWriteLanes, int MaximumReadCycles);

public sealed record RamStructuralMetric(string Name, string Unit);
public sealed record RamStructuralPareto(ImmutableArray<string> Objectives, string Direction,
    ImmutableArray<string> Selections);

/// <summary>Measured on canonical HWIR. Timing is declared in enabled edges, not wall time.</summary>
public sealed record RamStructuralRow(string Selection, RamArchitectureMetrics Metrics, int HwirNodes,
    int Muxes, int PhysicalPhases, RamPhysicalBudget PhysicalOperators, TransactionFsmTiming Timing,
    int DeclaredInitiationIntervalCeilingEnabledEdges, ImmutableArray<RamChannelPool> ChannelPools,
    ImmutableArray<RamUnitReservation> UnitReservations)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<RamBankReservations>? MemoryReservations { get; internal init; }

    /// <summary>Physical access order, guards, versions and dependency endpoints
    /// retained by the selected allocation. Endpoint indices address Accesses.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public RamMemorySchedule? MemorySchedule => Allocation?.MemorySchedule;

    [System.Text.Json.Serialization.JsonIgnore]
    public RamAllocationPlan? Allocation { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ModuleId { get; internal init; }

    internal IReadOnlyList<int> Costs => new int[] { HwirNodes, Metrics.Operations, Metrics.Registers, Muxes,
        Timing.MaximumEnabledEdges, DeclaredInitiationIntervalCeilingEnabledEdges };
}

public sealed record RamExplorationReport(string RequestSha256, string SnapshotSha256,
    string BirCheckpointSha256, string BirSha256, RamCapacitySearch? Search,
    ImmutableArray<string> RequestedSelections, RamPhysicalBudget? Budget,
    RamLoopBound Loop, ImmutableArray<RamBankLayout> Banks, ImmutableArray<RamFieldLayout> Fields,
    ImmutableArray<RamVariantCheckpoint> Variants, ImmutableArray<RamStructuralRow> StructuralRows,
    ImmutableArray<RamInfeasibleSelection> Infeasible, RamStructuralPareto Pareto)
{
    public ImmutableArray<RamPortLineageSelection> BuildPortLineage(CancellationToken token = default) =>
        RamPortLineage.Build(this, token);
    [System.Text.Json.Serialization.JsonIgnore]
    public RamArchitectureIntent? Intent { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? ParentIntentSha256
    {
        get
        {
            if (Intent is not { } intent) return null;
            if (RequestedSelections.IsDefault || Budget != intent.OperatorBudget ||
                !RequestedSelections.SequenceEqual(intent.Selections()))
                throw new InvalidDataException("RAM report differs from the applied intent.");
            return intent.IntentSha256();
        }
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public RamMemorySsaView? MemorySsa { get; internal init; }

    /// <summary>Opt-in SDK projection for a single physical selection. Does not
    /// reopen checkpoints, establish authority or import verification evidence.</summary>
    public byte[] EncodeMemoryPlan(string selection)
    {
        RamVariantCheckpoint variant = Variants.Single(v => v.Selection == selection);
        RamStructuralRow row = StructuralRows.Single(r => r.Selection == selection);
        if (variant.BirCheckpointSha256 != BirCheckpointSha256 || variant.BirSha256 != BirSha256 ||
            Loop.BirSha256 != BirSha256 || MemorySsa?.BirSha256 != BirSha256 ||
            row.Allocation is not { } plan ||
            (plan.Opcode ?? "dedicated") != selection || !plan.MatchesLoop(Loop))
            throw new InvalidDataException("RAM selection does not share the report's bounded BIR.");
        Dictionary<(string Block, string Target), RamBlockMemory> versions = MemorySsa.Blocks.ToDictionary(v => (v.Block, v.Target));
        foreach (RamLoopBound header in Loop.AllLoops())
        {
            string[] latches = header.Latches.ToArray();
            for (int i = 0; i < header.Banks.Length; i++)
            {
                RamLoopBank bank = header.Banks[i];
                if (Banks.Length != header.Banks.Length || Banks[i].Target != bank.Target ||
                    !versions.TryGetValue((header.Header, bank.Target), out RamBlockMemory? state) ||
                    state.EntryVersion != bank.HeaderVersion || state.PhiInputs is not { } inputs ||
                    inputs.Count != latches.Length + 1)
                    throw new InvalidDataException("RAM memory phi differs from the selected loop.");
                void RequireInput(string block, int expected)
                {
                    if (!inputs.TryGetValue(block, out int actual) || actual != expected ||
                        !versions.TryGetValue((block, bank.Target), out RamBlockMemory? source) || source.ExitVersion != actual)
                        throw new InvalidDataException("RAM memory phi differs from its predecessor.");
                }
                RequireInput(header.Preheader, bank.PreheaderVersion);
                for (int j = 0; j < latches.Length; j++)
                    RequireInput(latches[j], header.LatchBindings.IsDefault
                        ? bank.LatchVersion : header.LatchBindings[j].BankExitVersions[i]);
            }
        }
        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = "circuitweave.ram-sdk-memory-plan/v1",
            RequestSha256, SnapshotSha256, BirCheckpointSha256, BirSha256,
            variant.Selection, variant.ArchitectureCheckpointSha256, variant.HwirCheckpointSha256,
            variant.HwirSha256, Loop, MemorySsa, Fields,
            Banks = Banks.Select(b => new
            {
                b.Target, b.BackingRegion, b.Ordinal, b.Offset, b.Elements, b.InitialVersion,
                Accesses = b.Accesses.Select(a => new
                {
                    a.Phase, a.Order, a.IndexValue, a.DataValue, a.InputVersion, a.OutputVersion,
                    a.GuardValueId, RequiredReadOrders = a.RequiredReadOrders.IsDefault
                        ? (ImmutableArray<int>?)null : a.RequiredReadOrders
                })
            }),
            Allocation = plan, row.MemoryReservations, row.ChannelPools, row.UnitReservations,
            row.Timing, Verification, Publication
        });
    }
    public string Schema => Banks.Any(bank => bank.Elements > RamAllocationPlan.MaximumPublishedBankElements)
        ? "circuitweave.ram-sdk-exploration/v1" : Intent is null ? "circuitweave.ram-structural-exploration/v1" :
        Intent.Policies.Any(p => p.AddChannels.HasValue) ? "circuitweave.ram-sdk-exploration/v1" :
        "circuitweave.ram-structural-exploration/v3";
    public string Status => Intent is not null ? Outcome.Disposition.ToString() : Variants.IsEmpty ? "Infeasible" : "CandidateOnly";
    [System.Text.Json.Serialization.JsonIgnore]
    public RamSearchOutcome Outcome => RamSearchOutcomeClassifier.Classify(Variants, Infeasible);
    public string EvidenceScope => "StructuralHwirAndDeclaredTiming";
    public string BudgetScope => RamExplorationCapabilities.Current.BudgetScope;
    public string Verification => "NotRun";
    public string Publication => "NotRun";
    public ImmutableArray<RamStructuralMetric> Objectives => RamStructuralComparison.Objectives;
}

public static class RamStructuralComparison
{
    public static ImmutableArray<RamStructuralMetric> Objectives { get; } =
        [new("hwirNodes", "nodes"), new("operations", "operations"), new("registers", "registers"),
         new("muxes", "muxes"), new("maximumEnabledEdges", "enabledEdges"),
         new("declaredInitiationIntervalCeilingEnabledEdges", "enabledEdges")];

    public static RamStructuralPareto Pareto(IEnumerable<RamStructuralRow> rows) =>
        Pareto(rows, CancellationToken.None);

    public static RamStructuralPareto Pareto(IEnumerable<RamStructuralRow> rows, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(rows);
        int maximumRows = RamCapacitySearch.MaximumPairs + RamExplorationCapabilities.Current.BaseSelections.Length;
        RamStructuralRow[] bounded = rows.Take(maximumRows + 1).Select(row =>
        {
            token.ThrowIfCancellationRequested();
            return row;
        }).ToArray();
        if (bounded.Length > maximumRows || bounded.Any(r => r is null ||
                string.IsNullOrWhiteSpace(r.Selection) || r.Metrics is null || r.Timing is null ||
                r.Selection != (r.Metrics.SharedOpcode ?? "dedicated") ||
                !HardwareBuildSession.IsSha256(r.Metrics.HwirSha256) ||
                !HardwareBuildSession.IsSha256(r.Metrics.BirSha256) || r.Costs.Any(cost => cost < 0)) ||
            bounded.Select(r => r.Selection).Distinct(StringComparer.Ordinal).Count() != bounded.Length ||
            bounded.Select(r => r.Metrics.BirSha256).Distinct(StringComparer.Ordinal).Skip(1).Any())
            throw new InvalidDataException("Expected a bounded comparison of one RAM BIR.");
        return new([.. Objectives.Select(m => m.Name)], "Minimize",
            [.. RamArchitectureMetrics.ParetoSelections(bounded.Select(r => (r.Selection, r.Costs)), token)]);
    }

    /// <summary>Rank feasible, non-dominated physical implementations in the caller's
    /// objective order. Equal costs use the canonical selection name as a stable tie break.</summary>
    public static ImmutableArray<RamStructuralRow> Rank(RamExplorationReport report,
        ImmutableArray<string> priorities) => Rank(report, priorities, CancellationToken.None);

    public static ImmutableArray<RamStructuralRow> Rank(RamExplorationReport report,
        ImmutableArray<string> priorities, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(report);
        token.ThrowIfCancellationRequested();
        Dictionary<string, int> columns = ValidatePriorities(priorities);
        return RankValidated(report, priorities, columns, token);
    }

    internal static Dictionary<string, int> ValidatePriorities(ImmutableArray<string> priorities)
    {
        if (priorities.IsDefaultOrEmpty || priorities.Length > Objectives.Length ||
            priorities.Distinct(StringComparer.Ordinal).Count() != priorities.Length)
            throw new ArgumentException("Expected distinct structural objectives.", nameof(priorities));
        Dictionary<string, int> columns = Objectives.Select((metric, index) => (metric.Name, index))
            .ToDictionary(pair => pair.Name, pair => pair.index, StringComparer.Ordinal);
        if (priorities.Any(name => name is null || !columns.ContainsKey(name)))
            throw new ArgumentException("Unknown structural objective.", nameof(priorities));

        return columns;
    }

    private static ImmutableArray<RamStructuralRow> RankValidated(RamExplorationReport report,
        ImmutableArray<string> priorities, Dictionary<string, int> columns, CancellationToken token)
    {
        ImmutableArray<RamStructuralRow> rows = report.StructuralRows;
        if (rows.IsDefault || report.Variants.IsDefault || report.Infeasible.IsDefault ||
            rows.Length != report.Variants.Length ||
            !HardwareBuildSession.IsSha256(report.RequestSha256) ||
            !HardwareBuildSession.IsSha256(report.SnapshotSha256) ||
            !HardwareBuildSession.IsSha256(report.BirCheckpointSha256) ||
            !HardwareBuildSession.IsSha256(report.BirSha256) ||
            report.Loop is null || report.Loop.BirSha256 != report.BirSha256 ||
            report.Loop.MaximumEnabledEdges < 1)
            throw new InvalidDataException("Incomplete RAM comparison.");
        ImmutableArray<string> requested = report.RequestedSelections;
        int baseCount = RamExplorationCapabilities.Current.BaseSelections.Length;
        if (requested.IsDefaultOrEmpty || requested.Length > RamCapacitySearch.MaximumPairs + baseCount ||
            requested.Distinct(StringComparer.Ordinal).Count() != requested.Length ||
            (long)rows.Length + report.Infeasible.Length != requested.Length)
            throw new InvalidDataException("Incomplete RAM selection inventory.");
        if (report.Intent is { } intent)
        {
            if (report.Budget != intent.OperatorBudget || report.Search is not null ||
                !requested.SequenceEqual(intent.Selections()))
                throw new InvalidDataException("RAM inventory differs from the applied intent.");
        }
        else
        {
            // Legacy requests always prepend the base implementations to
            // the caller's distinct channel pairs. Explicit pairs retain caller order.
            string[] pairs = requested.Skip(baseCount).ToArray();
            if (pairs.Length == 0 || !HardwareCompiler.ValidRamVariantCapacities(pairs) ||
                !requested.SequenceEqual(HardwareCompiler.RamVariantSelections(pairs)) ||
                report.Search is { } search && (!search.Valid ||
                    !pairs.SequenceEqual(search.Policies())))
                throw new InvalidDataException("RAM inventory differs from the legacy request.");
        }
        Dictionary<string, int> positions = requested.Select((selection, index) => (selection, index))
            .ToDictionary(item => item.selection, item => item.index, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        void CheckOrder(IEnumerable<string> selections)
        {
            int previous = -1;
            foreach (string? selection in selections)
            {
                if (selection is null || !positions.TryGetValue(selection, out int index) ||
                    index <= previous || !seen.Add(selection))
                    throw new InvalidDataException("RAM outcomes do not partition the requested selections in order.");
                previous = index;
            }
        }
        if (rows.Any(row => row is null) || report.Infeasible.Any(item => item is null))
            throw new InvalidDataException("Missing RAM outcome.");
        CheckOrder(rows.Select(row => row.Selection));
        CheckOrder(report.Infeasible.Select(item => item.Selection));
        RamStructuralPareto actual = ValidateRankedRows(rows, token);
        if (report.Pareto is not { } claimed || claimed.Objectives.IsDefault || claimed.Selections.IsDefault ||
            claimed.Direction != actual.Direction || !claimed.Objectives.SequenceEqual(actual.Objectives) ||
            !claimed.Selections.SequenceEqual(actual.Selections))
            throw new InvalidDataException("RAM frontier differs from the structural rows.");
        HashSet<string> front = actual.Selections.ToHashSet(StringComparer.Ordinal);
        foreach ((RamStructuralRow? row, RamVariantCheckpoint? variant) in rows.Zip(report.Variants))
            if (variant is null || variant.Selection != row.Selection || variant.BirSha256 != report.BirSha256 ||
                variant.BirCheckpointSha256 != report.BirCheckpointSha256 || variant.Metrics != row.Metrics ||
                variant.HwirSha256 != row.Metrics.HwirSha256 || row.Metrics.BirSha256 != report.BirSha256 ||
                !HardwareBuildSession.IsSha256(variant.ArchitectureCheckpointSha256) ||
                !HardwareBuildSession.IsSha256(variant.HwirCheckpointSha256) ||
                (variant.RtlSha256 is not null && !HardwareBuildSession.IsSha256(variant.RtlSha256)) ||
                variant.LogicalMaximumEnabledEdges != report.Loop.MaximumEnabledEdges ||
                variant.LogicalMaximumEnabledEdges > variant.PhysicalMaximumEnabledEdges ||
                variant.PhysicalMaximumEnabledEdges != row.Timing.MaximumEnabledEdges ||
                row.DeclaredInitiationIntervalCeilingEnabledEdges != row.Timing.MaximumEnabledEdges)
                throw new InvalidDataException("Structural row differs from the selected physical variant.");

        token.ThrowIfCancellationRequested();
        return OrderFront(rows, priorities, columns, front);
    }

    private static RamStructuralPareto ValidateRankedRows(ImmutableArray<RamStructuralRow> rows,
        CancellationToken token)
    {
        RamStructuralPareto actual = Pareto(rows, token);
        // Every row participates in dominance, even when it loses the tie break.
        foreach (RamStructuralRow row in rows)
            if (row.Timing.MinimumEnabledEdges < 1 ||
                row.Timing.MinimumEnabledEdges > row.Timing.MaximumEnabledEdges ||
                row.DeclaredInitiationIntervalCeilingEnabledEdges != row.Timing.MaximumEnabledEdges ||
                row.PhysicalOperators is null or { Add: < 0 } or { Mul: < 0 } ||
                row.Metrics.SharedUnits < 0 || row.Metrics.OperandMuxes < 0 ||
                row.HwirNodes < (long)row.Metrics.Operations + row.Metrics.Registers + row.Muxes ||
                row.Metrics.Operations < (long)row.PhysicalOperators.Add + row.PhysicalOperators.Mul)
                throw new InvalidDataException("Ranked row has inconsistent physical counts or single-flight timing.");
        return actual;
    }

    /// <summary>Check a host-pinned structural inventory without performing synthesis or selecting a fallback.</summary>
    public static void ValidateRankedSelection(ImmutableArray<RamStructuralRow> rows,
        ImmutableArray<string> priorities, RamStructuralPareto claimed, RamVariantCheckpoint selected) =>
        ValidateRankedSelection(rows, priorities, claimed, selected, CancellationToken.None);

    public static void ValidateRankedSelection(ImmutableArray<RamStructuralRow> rows,
        ImmutableArray<string> priorities, RamStructuralPareto claimed, RamVariantCheckpoint selected,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (rows.IsDefaultOrEmpty || rows.Length > RamCapacitySearch.MaximumPairs + RamExplorationCapabilities.Current.BaseSelections.Length ||
            claimed is null || claimed.Objectives.IsDefault || claimed.Selections.IsDefault || selected is null)
            throw new InvalidDataException("Missing ranked inventory.");
        Dictionary<string, int> columns = ValidatePriorities(priorities);
        RamStructuralPareto actual = ValidateRankedRows(rows, token);
        if (claimed.Direction != actual.Direction || !claimed.Selections.SequenceEqual(actual.Selections) ||
            !claimed.Objectives.SequenceEqual(actual.Objectives))
            throw new InvalidDataException("Ranked frontier differs from the structural rows.");
        RamStructuralRow first = OrderFront(rows, priorities, columns, actual.Selections.ToHashSet(StringComparer.Ordinal)).First();
        if (!HardwareBuildSession.IsSha256(selected.BirCheckpointSha256) ||
            !HardwareBuildSession.IsSha256(selected.ArchitectureCheckpointSha256) ||
            !HardwareBuildSession.IsSha256(selected.HwirCheckpointSha256) ||
            selected.BirSha256 != first.Metrics.BirSha256 || selected.HwirSha256 != first.Metrics.HwirSha256 ||
            selected.RtlSha256 is not null || selected.LogicalMaximumEnabledEdges < 1 ||
            selected.LogicalMaximumEnabledEdges > selected.PhysicalMaximumEnabledEdges ||
            first.Selection != selected.Selection || first.Metrics != selected.Metrics ||
            first.Timing.MaximumEnabledEdges != selected.PhysicalMaximumEnabledEdges ||
            first.DeclaredInitiationIntervalCeilingEnabledEdges != selected.PhysicalMaximumEnabledEdges)
            throw new InvalidDataException("The selected checkpoint differs from the approved ordering.");
    }

    private static ImmutableArray<RamStructuralRow> OrderFront(ImmutableArray<RamStructuralRow> rows,
        ImmutableArray<string> priorities, Dictionary<string, int> columns, HashSet<string> front)
    {
        IEnumerable<(RamStructuralRow Row, IReadOnlyList<int> Costs)> candidates = rows.Where(row => front.Contains(row.Selection))
            .Select(row => (Row: row, row.Costs));
        IOrderedEnumerable<(RamStructuralRow Row, IReadOnlyList<int> Costs)> ordered = candidates.OrderBy(item => item.Costs[columns[priorities[0]]]);
        foreach (string? priority in priorities.Skip(1))
            ordered = ordered.ThenBy(item => item.Costs[columns[priority]]);
        return [.. ordered.ThenBy(item => item.Row.Selection, StringComparer.Ordinal).Select(item => item.Row)];
    }

    /// <summary>Reconstruct a published control certificate from pinned canonical bytes.
    /// The caller independently authenticates the manifest and RTL inventory.</summary>
    public static RamStructuralRow Open(string selection, ReadOnlySpan<byte> hwirBytes, string request,
        string snapshot, string bir, string hwir, string? rtl, RamAllocationPlan plan,
        RamControlBinding certificate, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(selection) || !HardwareBuildSession.IsSha256(request) ||
            !HardwareBuildSession.IsSha256(snapshot) || hwirBytes.Length is < 1 or > 64 * 1024 * 1024 || !HardwareBuildSession.IsSha256(bir) ||
            rtl is not null && !HardwareBuildSession.IsSha256(rtl) ||
            Convert.ToHexStringLower(SHA256.HashData(hwirBytes)) != hwir ||
            certificate is not { Loop: { } loop, Architecture: { } metrics } || plan is null ||
            plan.BirSha256 != bir || !plan.MatchesLoop(loop) || !plan.TryReservations(out _) ||
            certificate.SharedUnits.IsDefault)
            throw new InvalidDataException("Invalid RAM comparison inputs.");
        if (plan.MemorySchedule is { } schedule && schedule.Accesses.Where(row => row.OutputVersion.HasValue)
                .GroupBy(row => (row.Phase, row.Bank, row.Lane)).Any(group => group.Count() > 1))
            throw new InvalidDataException("FG11-WRITE-LANE-PROOF: Shared RAM write lanes require reopening the pinned BIR.");
        CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(codec.Deserialize(hwirBytes.ToArray()), token);
        if (!validation.Accepted || validation.Validated is not { TransactionFsm: { } transaction } design ||
            !hwirBytes.SequenceEqual(codec.Serialize(design)))
            throw new InvalidDataException("Expected canonical validated transaction HWIR.");
        TransactionFsmTiming timing = TransactionFsmTiming.From(transaction);
        RamControlBinding derived = RamControlBinding.Derive(loop, design, timing, request, snapshot, hwir, rtl, metrics, plan, canonicalOnly: true);
        if (!derived.SharedUnits.SequenceEqual(certificate.SharedUnits) ||
            derived != (certificate with { SharedUnits = derived.SharedUnits }))
            throw new InvalidDataException("RAM control certificate differs from physical bindings.");
        return Measure(selection, design.Design, plan, derived, timing);
    }

    /// <summary>Reconstruct a structural row from an issued, unpublished physical
    /// result. The selected row is never used as a source of physical counts.</summary>
    public static RamStructuralRow MeasureCandidate(CompilationResult<ClockedCompilationOutcome> result,
        string request, string snapshot, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        (ClockedCandidate? candidate, HwValidatedDesign? design) = result.OpenClockedPublication(request, snapshot);
        if (result.Profile.Allocation is not { } plan || result.Profile.LoopBound is not { } witness ||
            candidate.TransactionTiming is not { } timing)
            throw new InvalidDataException("Expected a complete physical RAM candidate.");
        RamStructuralRow row = Measure(plan.Opcode ?? "dedicated", design.Design, plan, witness, timing);
        token.ThrowIfCancellationRequested();
        return row;
    }

    internal static RamStructuralRow Measure(string selection, HwDesign design, RamAllocationPlan plan,
        RamControlBinding binding, TransactionFsmTiming timing)
    {
        if (design.Modules is not [var module] || string.IsNullOrWhiteSpace(design.TopModule) ||
            module.Id != design.TopModule || module.Instances.Count != 0 || module.Nodes.OfType<HwInstanceNode>().Any())
            throw new InvalidDataException("RAM lineage requires a single top-level module without child instances.");
        if (selection != (plan.Opcode ?? "dedicated") || !plan.MatchesLoop(binding.Loop) ||
            !plan.TryReservations(out ImmutableArray<RamUnitReservation> reservations) || module.Contract?.Timing is not { } contract ||
            timing.MaximumEnabledEdges != plan.MaximumEnabledEdges(binding.Loop.MaximumEnabledEdges) ||
            contract.LatencyCycles != timing.MaximumEnabledEdges || contract.InitiationInterval != timing.MaximumEnabledEdges)
            throw new InvalidDataException("RAM selection or declared timing differs from its allocation.");
        return new(selection, binding.Architecture, module.Nodes.Count, module.Nodes.OfType<HwMuxNode>().Count(),
            plan.PhysicalPhaseCount(), RamPhysicalBudget.Count(module), timing, contract.InitiationInterval,
            plan.ChannelPools(), reservations)
        {
            Allocation = plan, ModuleId = module.Id,
            MemoryReservations = plan.MemorySchedule is not { } schedule ? null :
                [.. plan.Banks.Select(bank =>
                {
                    global::CircuitWeave.Frontend.RamScheduledMemoryAccess[] accesses = schedule.Accesses.Where(a => a.Bank == bank.Ordinal).ToArray();
                    return new RamBankReservations(bank.Ordinal, bank.Target, 1, schedule.Policy.WritePorts,
                        accesses.Count(a => a.OutputVersion is null),
                        accesses.Where(a => a.OutputVersion.HasValue).Select(a => a.Lane + 1).DefaultIfEmpty().Max(),
                        accesses.Where(a => a.OutputVersion is null).Select(a => a.Cycle + 1).DefaultIfEmpty().Max());
                })]
        };
    }
}
