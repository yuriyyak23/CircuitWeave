using System.Collections.Immutable;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Contracts;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public enum RamFoldedDisposition
{
    CandidateOnly,
    UnsupportedAllocation,
    UnsupportedLoop,
    ScheduleRefused,
    MaterializationRefused,
    NodeBudgetRefused,
    ProfileLimitRefused
}

public sealed record RamFoldedScheduleRefusal(ModuloScheduleOutcome Outcome, int InitiationInterval,
    int ResourceMinimumII, long? RecurrenceMinimumII);

public sealed record RamFoldedSearchRow(string Selection, string ParentHwirCheckpointSha256,
    string ParentHwirSha256, string ParentArchitectureCheckpointSha256, RamFoldedDisposition Disposition,
    RamFoldedScheduleRefusal? ScheduleRefusal = null, string? CertificateSha256 = null,
    string? LoweredHwirSha256 = null, string? MappingSha256 = null,
    int? CertifiedInitiationInterval = null, int? ParentInitiationInterval = null);

public sealed record RamFoldedSearchProgress(ImmutableArray<RamFoldedSearchRow> Rows, bool IsComplete, bool Cancelled = false);

public sealed partial class HardwareCompiler
{
    /// <summary>Explore and replay folded candidates for the exact admitted physical variants.
    /// The returned metadata confers no publication authority.</summary>
    public async Task<ImmutableArray<RamFoldedSearchRow>> ExploreFoldedRamAlternativesAsync(
        HardwareMemoryBirRequest input, CompilerStageStore store, RamExplorationReport baseline,
        TimeSpan budget, CancellationToken token = default)
    {
        RamFoldedSearchProgress progress = await ExploreFoldedRamAlternativesWithPrefixAsync(input, store, baseline, budget, token)
            .ConfigureAwait(false);
        if (progress.Cancelled) throw new OperationCanceledException(token);
        if (!progress.IsComplete) throw new TimeoutException("Folded RAM search exceeded its time budget.");
        return progress.Rows;
    }

    /// <summary>Return only completed, ordered parent results on budget expiry.
    /// Caller cancellation returns the completed prefix with Cancelled set.
    /// Invalid provenance still propagates.</summary>
    public async Task<RamFoldedSearchProgress> ExploreFoldedRamAlternativesWithPrefixAsync(
        HardwareMemoryBirRequest input, CompilerStageStore store, RamExplorationReport baseline,
        TimeSpan budget, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(baseline);
        if (budget <= TimeSpan.Zero || budget > TimeSpan.FromSeconds(RamArchitectureIntent.MaximumSeconds))
            throw new ArgumentOutOfRangeException(nameof(budget));
        if (baseline.RequestSha256 != request || baseline.SnapshotSha256 != snapshot ||
            baseline.Variants.IsDefault || baseline.StructuralRows.IsDefault ||
            baseline.Variants.Length > RamCapacitySearch.MaximumPairs + RamExplorationCapabilities.Current.BaseSelections.Length ||
            baseline.StructuralRows.Length != baseline.Variants.Length ||
            baseline.Variants.Select(v => v.Selection).Distinct(StringComparer.Ordinal).Count() != baseline.Variants.Length ||
            baseline.StructuralRows.Select(r => r.Selection).Distinct(StringComparer.Ordinal).Count() != baseline.StructuralRows.Length)
            throw new InvalidDataException("Folded search requires one bounded admitted RAM report.");

        if (token.IsCancellationRequested) return new([], false, true);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        limit.CancelAfter(budget);
        CancellationToken cancellation = limit.Token;
        ImmutableArray<RamFoldedSearchRow>.Builder rows = ImmutableArray.CreateBuilder<RamFoldedSearchRow>(baseline.Variants.Length);

        void CheckBudget()
        {
            // A timer callback may be delayed while workers are busy. Do not start
            // another parent or extend the verified prefix after the deadline.
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= budget)
                limit.Cancel();
            cancellation.ThrowIfCancellationRequested();
        }

        void CompleteRow(RamFoldedSearchRow row)
        {
            CheckBudget();
            rows.Add(row);
        }

        try
        {
            foreach (RamVariantCheckpoint variant in baseline.Variants)
            {
                CheckBudget();
                RamStructuralRow row = baseline.StructuralRows.Single(r => r.Selection == variant.Selection);
                if (variant.BirCheckpointSha256 != baseline.BirCheckpointSha256 ||
                    variant.BirSha256 != baseline.BirSha256 || baseline.Loop.BirSha256 != baseline.BirSha256 ||
                    row.Allocation is not { } allocation || allocation.BirSha256 != baseline.BirSha256 ||
                    (allocation.Opcode ?? "dedicated") != variant.Selection ||
                    row.Metrics.HwirSha256 != variant.HwirSha256 ||
                    !HardwareBuildSession.IsSha256(variant.HwirCheckpointSha256) ||
                    !HardwareBuildSession.IsSha256(variant.HwirSha256) ||
                    !HardwareBuildSession.IsSha256(variant.ArchitectureCheckpointSha256))
                    throw new InvalidDataException("Folded search variant differs from the admitted RAM report.");

                // Reopen the exact parent even for unsupported allocations. A report is
                // descriptive metadata and cannot establish checkpoint authority.
                PersistentHardwareMemoryStages stages = persistentMemory ?? throw new InvalidDataException("A persistent RAM frontend is required.");
                MemoryBirCheckpointResult parent = await stages.ResumePhysicalAsync(input, snapshot, request, store,
                    variant.HwirCheckpointSha256, variant.Selection == "dedicated" ? null : variant.Selection,
                    cancellation, requireHwir: true).ConfigureAwait(false);
                if (parent.CheckpointSha256 != variant.HwirCheckpointSha256 ||
                    parent.ReplayedHwirSha256 != variant.HwirSha256 ||
                    parent.BirCheckpointSha256 != baseline.BirCheckpointSha256 ||
                    parent.BirSha256 != baseline.BirSha256 ||
                    parent.ArchitectureCheckpointSha256 != variant.ArchitectureCheckpointSha256 ||
                    parent.Allocation is not { } retained ||
                    retained.BirSha256 != baseline.BirSha256 || retained.Opcode != allocation.Opcode)
                    throw new InvalidDataException("Folded search parent differs from the admitted RAM report.");
                RamFoldedSearchRow result = new RamFoldedSearchRow(variant.Selection, variant.HwirCheckpointSha256,
                    variant.HwirSha256, variant.ArchitectureCheckpointSha256, RamFoldedDisposition.UnsupportedAllocation);
                bool dedicated = variant.Selection == "dedicated";
                if (retained.MemorySchedule is not null || retained.Units.IsDefault ||
                    retained.Units.Any(u => u.Timing is not null) ||
                    (!dedicated && !IsSharedWritebackSelection(variant.Selection)) ||
                    (dedicated != retained.Units.IsEmpty))
                {
                    CompleteRow(result);
                    continue;
                }

                // Check the supported control shape before invoking the materializer.
                RamLoopBound loop = parent.ReferenceState?.LoopBound ?? throw new InvalidDataException("Missing retained RAM loop.");
                if (loop.BirSha256 != baseline.BirSha256)
                    throw new InvalidDataException("Retained loop differs from the admitted BIR.");
                if (!SupportsFoldedLoop(loop, cancellation))
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.UnsupportedLoop });
                    continue;
                }
                int parentII = RamWritebackSchedule.InitiationInterval(loop, cancellation);
                if (parentII is < 3 or > 1024 || !SupportsFoldedWrites(parent, retained, loop, cancellation))
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.UnsupportedLoop });
                    continue;
                }
                int headerPhase = loop.Phases.Single(p => p.Block == loop.Header).Phase;
                IRamTransactionState reference = parent.ReferenceState!;
                ImmutableArray<RamPhaseBranch> branches = reference.GetPhaseBranches(cancellation);
                ImmutableArray<RamPhaseTransfer> transfers = reference.GetPhaseTransfers(cancellation);
                ImmutableArray<RamPhaseOperation> operations = reference.GetPhaseOperations(cancellation);
                ImmutableArray<RamBankLayout> banks = reference.BankLayouts;
                if (banks.Length > 4 || banks.Sum(bank => (long)bank.Accesses.Length) > 512 ||
                    operations.Length > 1024 || transfers.Length > 16384 || branches.Length > 32)
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.ProfileLimitRefused });
                    continue;
                }
                if (branches.IsDefaultOrEmpty || branches.Count(b => b.Phase == headerPhase && b.HeaderFusionEligible) != 1 ||
                    transfers.IsDefault || transfers.Any(t =>
                        (t.ProducerPhase == headerPhase || t.ConsumerPhase == headerPhase) && t.ArgumentOrdinal is not >= 0))
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.UnsupportedLoop });
                    continue;
                }
                if (retained.Units.Any(unit => unit.Uses.Any(use => use.Phase == headerPhase)))
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.UnsupportedAllocation });
                    continue;
                }
                bool replayStarted = false;
                try
                {
                    RamWritebackCandidate candidate = await PipelineRamWritebackCoreAsync(input, store, variant.HwirCheckpointSha256,
                        variant.Selection, true, null, false, cancellation, bindBirSchedule: true,
                        bindSharedSchedule: !dedicated, fullBirSchedule: true,
                        headerFusion: HeaderFusionMode.Materialize, includeMapping: true, reportProfileRefusal: true)
                        .ConfigureAwait(false);
                    CheckBudget();
                    if (candidate.RequestSha256 != request || candidate.SnapshotSha256 != snapshot ||
                        candidate.Plan.BirSha256 != baseline.BirSha256 ||
                        candidate.Plan.ParentArchitectureSha256 != variant.ArchitectureCheckpointSha256 ||
                        candidate.Plan.ParentCheckpointSha256 != variant.HwirCheckpointSha256 ||
                        candidate.Plan.ParentHwirSha256 != variant.HwirSha256)
                        throw new InvalidDataException("Folded candidate differs from the admitted parent.");

                    if (candidate.Result.Outcome != CompilerOutcome.CandidateOnly || candidate.Result.Candidate is not { } lowered)
                    {
                        CompleteRow(result with { Disposition = RamFoldedDisposition.MaterializationRefused });
                        continue;
                    }
                    if (candidate.Certificate is not { } certificate || candidate.CertificateSha256 is not { } certPin ||
                        candidate.MemoryMappingSha256 is not { } mappingPin ||
                        !HardwareBuildSession.IsSha256(certPin) || !HardwareBuildSession.IsSha256(mappingPin) ||
                        !HardwareBuildSession.IsSha256(lowered.HwirSha256) ||
                        lowered.HwirSha256 == variant.HwirSha256 || certificate.InitiationInterval != parentII - 1)
                        throw new InvalidDataException("Folded candidate omitted its verified pins.");

                    // Replay the actual lowering with the retained certificate and HWIR pins.
                    // Replay also binds the memory mapping pin.
                    replayStarted = true;
                    RamWritebackCandidate replay = dedicated
                        ? await ReplayRamWritebackHeaderFusionMappingAsync(input, store, variant.HwirCheckpointSha256,
                            certPin, lowered.HwirSha256, mappingPin, false, cancellation).ConfigureAwait(false)
                        : await ReplaySharedRamWritebackHeaderFusionMappingAsync(input, store, variant.HwirCheckpointSha256,
                            variant.Selection, certPin, lowered.HwirSha256, mappingPin, false, cancellation).ConfigureAwait(false);
                    cancellation.ThrowIfCancellationRequested();
                    if (replay.Result.Outcome != CompilerOutcome.CandidateOnly ||
                        replay.Result.Candidate?.HwirSha256 != lowered.HwirSha256 ||
                        replay.CertificateSha256 != certPin ||
                        replay.MemoryMappingSha256 != mappingPin)
                        throw new InvalidDataException("Folded candidate failed exact replay.");

                    CompleteRow(result with { Disposition = RamFoldedDisposition.CandidateOnly,
                        CertificateSha256 = certPin, LoweredHwirSha256 = lowered.HwirSha256,
                        MappingSha256 = mappingPin, CertifiedInitiationInterval = certificate.InitiationInterval,
                        ParentInitiationInterval = parentII });
                }
                catch (RamWritebackProfileLimitException) when (!replayStarted)
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.ProfileLimitRefused });
                }
                catch (RamFoldedNodeBudgetException) when (!replayStarted)
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.NodeBudgetRefused });
                }
                catch (RamWritebackScheduleRefusedException refusal) when (!replayStarted)
                {
                    CompleteRow(result with { Disposition = RamFoldedDisposition.ScheduleRefused,
                        ParentInitiationInterval = parentII,
                        ScheduleRefusal = new(refusal.Outcome, refusal.InitiationInterval,
                            refusal.ResourceMinimumII, refusal.RecurrenceMinimumII) });
                }
                catch (RamWritebackScheduleRefusedException refusal)
                {
                    throw new InvalidDataException("Retained folded RAM schedule was refused during exact replay.", refusal);
                }
            }
            token.ThrowIfCancellationRequested();
            return new(rows.MoveToImmutable(), true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || limit.IsCancellationRequested)
        {
            if (token.IsCancellationRequested) return new(rows.ToImmutable(), false, true);
            return new(rows.ToImmutable(), rows.Count == baseline.Variants.Length);
        }
    }
    private static bool SupportsFoldedLoop(RamLoopBound loop, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!loop.HasCanonicalLoop() || !loop.NestedLoops.IsDefault || loop.Latches.Count() != 1 ||
            !loop.Banks.Any(bank => bank.WriteCount > 0))
            return false;
        Dictionary<string, RamControlPhase> phases = loop.Phases.ToDictionary(p => p.Block, StringComparer.Ordinal);
        if (!phases.TryGetValue(loop.Header, out RamControlPhase? header) || header.TrueTarget is null ||
            header.FalseTarget is null || !phases.TryGetValue(loop.Latch, out RamControlPhase? latch) ||
            latch.TrueTarget != loop.Header || latch.FalseTarget is not null || loop.Header == loop.Latch)
            return false;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal) { loop.Header };
        string? current = header.TrueTarget;
        while (current != loop.Latch)
        {
            token.ThrowIfCancellationRequested();
            if (current is null || !seen.Add(current) || !phases.TryGetValue(current, out RamControlPhase? phase) ||
                phase.FalseTarget is not null)
                return false;
            current = phase.TrueTarget;
        }
        return !seen.Contains(loop.Latch) && !seen.Contains(header.FalseTarget) &&
            header.FalseTarget != loop.Latch && !seen.Contains(loop.Preheader) && loop.Latch != loop.Preheader;
    }
    private static bool SupportsFoldedWrites(MemoryBirCheckpointResult parent, RamAllocationPlan allocation,
        RamLoopBound loop, CancellationToken token)
    {
        if (parent.Validation.Validated?.Design.Modules is not [var module])
            throw new InvalidDataException("Missing retained RAM module.");
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        int latch = loop.Phases.Single(p => p.Block == loop.Latch).Phase;
        string pc = $"cw_pc_{latch}";
        int header = loop.Phases.Single(p => p.Block == loop.Header).Phase;
        ImmutableArray<RamBankLayout> banks = parent.ReferenceState?.BankLayouts
            ?? throw new InvalidDataException("Missing retained RAM bank layouts.");
        // Folding removes the separate header edge. The current materializer
        // requires all memory accesses to be outside the header and writes at the latch.
        foreach (RamBankLayout bank in banks)
        foreach (RamBankAccess access in bank.Accesses)
        {
            token.ThrowIfCancellationRequested();
            if (access.Phase == header || access.IsWrite && access.Phase != latch)
                return false;
        }
        bool writes = false;
        foreach (RamRegisterBank bank in allocation.Banks)
        for (int i = 0; i < bank.Elements; i++)
        {
            token.ThrowIfCancellationRequested();
            string id = $"cw_mem_{bank.Ordinal}_{i}";
            if (nodes.GetValueOrDefault(id) is not HwRegisterNode reg)
                throw new InvalidDataException("Retained RAM register bank is incomplete.");
            if (reg.NextValue == id) continue;
            // A valid physical bank can be written in another phase. The
            // pending-image materializer only supports latch-gated writes.
            if (nodes.GetValueOrDefault(reg.NextValue) is not HwMuxNode gate ||
                gate.Condition != pc || gate.WhenFalse != id)
                return false;
            writes = true;
        }
        return writes;
    }
}


