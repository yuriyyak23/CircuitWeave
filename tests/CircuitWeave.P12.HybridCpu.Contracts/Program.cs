using System.Collections.Immutable;
using CircuitWeave.HybridCPU;

var positive = 0;
var negative = 0;
var mutation = 0;
var replays = 0;

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("P12 smoke failure: " + message);
}
void Positive(bool condition, string message) { Check(condition, message); positive++; }
void MustContain(IEnumerable<HybridCpuDiagnostic> diagnostics, string code, string message)
{
    Check(diagnostics.Any(d => d.Code == code), message + " did not emit " + code);
    negative++;
}
void ExpectRefusal(Action invoke, string code)
{
    try { invoke(); }
    catch (HybridCpuContractException exception)
    {
        Check(exception.Code == code, "Unexpected blocked adapter diagnostic: " + exception.Code);
        negative++;
        return;
    }
    throw new InvalidOperationException("P12 adapter unexpectedly elaborated.");
}

var arch = HybridCpuArchitecture.Inventory;
Positive(arch.Id == "hybridcpu.arch.typed-lanes.v1", "stable architecture contract ID");
Positive(HybridCpuContractIds.Lane(6) == "hybridcpu.lane.6.v1" &&
    HybridCpuContractIds.Effect(HybridCpuEffectKind.Memory) == "hybridcpu.effect.memory.v1",
    "known stable lane/effect ID functions");
ExpectRefusal(() => { _ = HybridCpuContractIds.Lane(-1); },
    HybridCpuDiagnosticCodes.InvalidContractId);
ExpectRefusal(() => { _ = HybridCpuContractIds.Lane(8); },
    HybridCpuDiagnosticCodes.InvalidContractId);
ExpectRefusal(() => { _ = HybridCpuContractIds.Effect((HybridCpuEffectKind)99); },
    HybridCpuDiagnosticCodes.InvalidContractId);
mutation += 3;
Positive(arch.SmtContexts == 4 && arch.VliwWidth == 8, "4 SMT contexts and 8 typed lanes");
Positive(HybridCpuArchitecture.Validate(arch).IsEmpty, "canonical descriptor invariant");
Positive(arch.Lanes.Select(l => l.Id).Distinct(StringComparer.Ordinal).Count() == 8,
    "stable lane IDs are distinct");
Positive(arch.Lanes.Take(4).All(l => l.Role == HybridCpuLaneRole.ScalarAlu) &&
    arch.Lanes.Skip(4).Take(2).All(l => l.Role == HybridCpuLaneRole.LoadStore),
    "four ALU and two LSU lanes");
Positive(arch.Lanes[6].Role == HybridCpuLaneRole.SharedDmaMatrixTile &&
    arch.Lanes[6].HardPinned && arch.Lanes[6].FunctionalScope == "DMA/MatrixTile" &&
    arch.Lanes[7].Role == HybridCpuLaneRole.BranchSystem,
    "lane6 DMA/MatrixTile HardPinned and lane7 branch/system");
Positive(arch.Effects.Select(e => e.Kind).ToHashSet().SetEquals(
    Enum.GetValues<HybridCpuEffectKind>()), "PC, retire, memory, trap effects");
Positive(arch.SchedulingDomains[0].Domain == HybridCpuScheduleDomain.SoftwareVliwNomination &&
    arch.SchedulingDomains[1].Domain == HybridCpuScheduleDomain.RtlCycleExecution,
    "software scheduling and RTL cycle scheduling are separate contracts");

MustContain(HybridCpuArchitecture.Validate(arch with { SmtContexts = 3 }),
    HybridCpuDiagnosticCodes.SmtCount, "wrong SMT count");
mutation++;
MustContain(HybridCpuArchitecture.Validate(arch with { VliwWidth = 7 }),
    HybridCpuDiagnosticCodes.LaneShape, "wrong VLIW width");
mutation++;
MustContain(HybridCpuArchitecture.Validate(arch with
{
    Lanes = arch.Lanes.SetItem(6, arch.Lanes[6] with
    {
        Role = HybridCpuLaneRole.LoadStore,
        FunctionalScope = "load-store"
    })
}), HybridCpuDiagnosticCodes.LaneIdentity, "lane6 remapped");
mutation++;
MustContain(HybridCpuArchitecture.Validate(arch with
{
    Lanes = arch.Lanes.SetItem(6, arch.Lanes[6] with { HardPinned = false })
}), HybridCpuDiagnosticCodes.HardPin, "lane6 unpinned");
mutation++;
MustContain(HybridCpuArchitecture.Validate(arch with
{
    Effects = arch.Effects.Where(e => e.Kind != HybridCpuEffectKind.Memory).ToImmutableArray()
}), HybridCpuDiagnosticCodes.MissingEffect, "missing memory effect descriptor");
mutation++;
var defaultArrays = HybridCpuArchitecture.Validate(arch with
{
    Lanes = default,
    Effects = default,
    SchedulingDomains = default
});
MustContain(defaultArrays, HybridCpuDiagnosticCodes.LaneShape, "missing lanes array");
MustContain(defaultArrays, HybridCpuDiagnosticCodes.MissingEffect, "missing effects array");
MustContain(defaultArrays, HybridCpuDiagnosticCodes.SchedulingBoundary, "missing scheduling domains");
mutation++;
MustContain(HybridCpuArchitecture.Validate(arch with
{
    SchedulingDomains = ImmutableArray.Create(
        new HybridCpuScheduleContract(HybridCpuContractIds.SoftwareVliw,
            HybridCpuScheduleDomain.SoftwareVliwNomination),
        new HybridCpuScheduleContract(HybridCpuContractIds.RtlCycle,
            HybridCpuScheduleDomain.SoftwareVliwNomination))
}), HybridCpuDiagnosticCodes.SchedulingBoundary, "VLIW and RTL scheduling conflation");
mutation++;

HybridCpuRetireObservation[] goodTrace =
[
    new(10, 0, 1, 0, true, true, false, false, false, false),
    new(11, 1, 1, 4, true, true, true, true, false, false),
    new(12, 0, 2, 7, true, true, false, false, true, true),
    new(13, 2, 1, 6, true, true, true, true, false, false),
    new(14, 3, 1, 7, true, true, false, false, false, false)
];
Positive(HybridCpuArchitecture.ValidateRetireTrace(arch, goodTrace).IsEmpty,
    "interleaved SMT contexts preserve global and per-context retire order");
Positive(goodTrace.Select(entry => entry.ContextIndex).Distinct().Count() == 4,
    "retire metadata smoke explicitly includes all four SMT contexts");
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    Array.Empty<HybridCpuRetireObservation>()),
    HybridCpuDiagnosticCodes.EmptyRetireTrace, "empty trace must not be treated as qualifying evidence");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[0], goodTrace[1] with { GlobalOrder = 10 }]),
    HybridCpuDiagnosticCodes.RetireOrdering, "global retire order regression");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[0], goodTrace[2] with { ContextOrder = 1 }]),
    HybridCpuDiagnosticCodes.RetireOrdering, "per-context retire order regression");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[1] with { ContextIndex = 4 }]),
    HybridCpuDiagnosticCodes.InvalidRetireContext, "invalid SMT index");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[1] with { HasMemoryEffect = false }]),
    HybridCpuDiagnosticCodes.RetireEffect, "missing memory effect at retire");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[1] with { IsMemoryOperation = false, HasMemoryEffect = false }]),
    HybridCpuDiagnosticCodes.RetireEffect, "LSU lane cannot hide its memory effect by declaring non-memory");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[1] with { IsMemoryOperation = false, HasMemoryEffect = true }]),
    HybridCpuDiagnosticCodes.RetireEffect, "LSU lane must keep its memory-operation classification");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[3] with { HasMemoryEffect = false }]),
    HybridCpuDiagnosticCodes.RetireEffect, "declared DMA memory effect must not disappear");
mutation++;
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch,
    [goodTrace[2] with { HasTrapEffect = false }]),
    HybridCpuDiagnosticCodes.RetireEffect, "missing trap effect at retire");
mutation++;

// A lazy infinite producer must terminate at the explicit metadata-window budget.
static IEnumerable<HybridCpuRetireObservation> Sequence(ulong? limit)
{
    for (ulong index = 0; limit is null || index < limit.Value; index++)
        yield return new HybridCpuRetireObservation(
            index, (int)(index % 4), index / 4, 0,
            true, true, false, false, false, false);
}
Positive(HybridCpuArchitecture.ValidateRetireTrace(arch,
    Sequence((ulong)HybridCpuArchitecture.MaxRetireObservations)).IsEmpty,
    "exact retire-window budget is accepted");
MustContain(HybridCpuArchitecture.ValidateRetireTrace(arch, Sequence(null)),
    HybridCpuDiagnosticCodes.RetireTraceLimit, "infinite retire source is bounded and refused");
mutation++;

var stateContracts = HybridCpuStateInventory.Contracts;
Positive(stateContracts.Length == 3 &&
    stateContracts.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() == 3,
    "counter scheduler SRF stable identities");
Positive(stateContracts.All(c => c.NominalClockName == "core_clk" &&
    c.NominalResetName == "core_reset" && c.RequiredFacts.Length > 0 &&
    c.RequiredFacts.All(f => f.QualifiedValue is null)),
    "clock/reset names are nominal; all unproven temporal facts explicitly blocked");
Positive(stateContracts.Single(c => c.Kind == HybridCpuStateKind.MicroOpScheduler)
    .ManagedStorageTypes.Contains("MicroOp?[]") &&
    stateContracts.Single(c => c.Kind == HybridCpuStateKind.StreamRegisterFile)
    .ManagedStorageTypes.SequenceEqual(["RegisterEntry[]", "byte[]"]),
    "CLR arrays inventoried as software storage, not RAM");
Positive(stateContracts.Single(c => c.Kind == HybridCpuStateKind.MicroOpScheduler)
    .RequiredFacts.Any(f => f.Kind == HybridCpuTemporalFactKind.PackedNominationLayout) &&
    stateContracts.Single(c => c.Kind == HybridCpuStateKind.StreamRegisterFile)
    .RequiredFacts.Any(f => f.Kind == HybridCpuTemporalFactKind.ReadDuringWrite) &&
    stateContracts.Single(c => c.Kind == HybridCpuStateKind.StreamRegisterFile)
    .RequiredFacts.Any(f => f.Kind == HybridCpuTemporalFactKind.ReadWriteCollision),
    "packed nomination and SRAM temporal semantics are explicit unknowns");

// Each state contract must keep all five unqualified clock/reset/stall facts.
HybridCpuTemporalFactKind[] commonTemporalFacts =
[
    HybridCpuTemporalFactKind.ClockEdge,
    HybridCpuTemporalFactKind.ResetPolarity,
    HybridCpuTemporalFactKind.ResetKind,
    HybridCpuTemporalFactKind.ResetPriority,
    HybridCpuTemporalFactKind.StallTransition
];
foreach (var state in stateContracts)
{
    Positive(commonTemporalFacts.All(kind => state.RequiredFacts.Any(fact => fact.Kind == kind)),
        "missing mandatory edge/reset/stall inventory fact: " + state.Id);
    Positive(state.RequiredFacts.Select(fact => fact.Id).Distinct(StringComparer.Ordinal).Count() ==
        state.RequiredFacts.Length &&
        state.RequiredFacts.All(fact => fact.QualifiedValue is null),
        "temporal facts are unique and stay unqualified: " + state.Id);
}
Positive(stateContracts.Single(s => s.Kind == HybridCpuStateKind.GlobalCycleCounter)
    .RequiredFacts.Select(f => f.Kind).SequenceEqual(
        [..commonTemporalFacts, HybridCpuTemporalFactKind.CounterTransition]),
    "counter preserves exact required temporal fact list");
Positive(stateContracts.Single(s => s.Kind == HybridCpuStateKind.MicroOpScheduler)
    .RequiredFacts.Select(f => f.Kind).SequenceEqual(
        [..commonTemporalFacts,
         HybridCpuTemporalFactKind.SmtArbitration,
         HybridCpuTemporalFactKind.PackedNominationLayout,
         HybridCpuTemporalFactKind.NominationHandshake,
         HybridCpuTemporalFactKind.TrapReplay]),
    "scheduler preserves exact arbitration and packed nomination unknowns");
Positive(stateContracts.Single(s => s.Kind == HybridCpuStateKind.StreamRegisterFile)
    .RequiredFacts.Select(f => f.Kind).SequenceEqual(
        [..commonTemporalFacts,
         HybridCpuTemporalFactKind.PortGeometry,
         HybridCpuTemporalFactKind.StorageGeometry,
         HybridCpuTemporalFactKind.ReadLatency,
         HybridCpuTemporalFactKind.ReadDuringWrite,
         HybridCpuTemporalFactKind.ReadWriteCollision]),
    "SRF preserves exact port and memory collision unknowns");
Positive(stateContracts.Single(s => s.Kind == HybridCpuStateKind.GlobalCycleCounter)
    .RequiredFacts.Any(f => f.Id == "hybridcpu.scheduler.global-cycle.v1.required.clockedge.v1") &&
    stateContracts.Single(s => s.Kind == HybridCpuStateKind.MicroOpScheduler)
    .RequiredFacts.Any(f => f.Id == "hybridcpu.scheduler.nomination.v1.required.packednominationlayout.v1") &&
    stateContracts.Single(s => s.Kind == HybridCpuStateKind.StreamRegisterFile)
    .RequiredFacts.Any(f => f.Id == "hybridcpu.memory.srf.v1.required.readwritecollision.v1"),
    "cross-release stable state diagnostic fact identifiers");

foreach (var state in stateContracts)
{
    var assessment = HybridCpuStateInventory.Evaluate(
        HybridCpuStateInventory.NominalRequest(state.Id));
    Positive(assessment.Status == HybridCpuStateAdmissionStatus.Blocked &&
        !assessment.CanElaborateOrEmitRtl, "unqualified state must remain blocked: " + state.Id);
    MustContain(assessment.Diagnostics, HybridCpuDiagnosticCodes.MissingTemporalFact,
        "missing clock/reset/stall or port evidence");
    MustContain(assessment.Diagnostics, HybridCpuDiagnosticCodes.NoStateImplementation,
        "no real state adapter");
}

var scheduler = HybridCpuStateInventory.NominalRequest(HybridCpuContractIds.Scheduler);
MustContain(HybridCpuStateInventory.Evaluate(scheduler with { ClockName = "unrelated_clock" }).Diagnostics,
    HybridCpuDiagnosticCodes.WrongClockOrReset, "unqualified clock mutation");
mutation++;
var badReset = HybridCpuStateInventory.Evaluate(
    HybridCpuStateInventory.NominalRequest(HybridCpuContractIds.StreamRegisterFile) with
    { ResetName = "wrong_reset" });
MustContain(badReset.Diagnostics, HybridCpuDiagnosticCodes.WrongClockOrReset, "unsupported SRF reset");
Positive(badReset.Status == HybridCpuStateAdmissionStatus.Refused &&
    !badReset.CanElaborateOrEmitRtl, "wrong reset must never qualify SRF");
mutation++;
MustContain(HybridCpuStateInventory.Evaluate(scheduler with
{
    ScheduleDomain = HybridCpuScheduleDomain.SoftwareVliwNomination
}).Diagnostics, HybridCpuDiagnosticCodes.SchedulerDomain, "software VLIW used as cycle scheduler");
mutation++;
MustContain(HybridCpuStateInventory.Evaluate(scheduler with { InferRamFromManagedArrays = true }).Diagnostics,
    HybridCpuDiagnosticCodes.ImplicitRam, "implicit nomination RAM");
mutation++;
MustContain(HybridCpuStateInventory.Evaluate(
    HybridCpuStateInventory.NominalRequest(HybridCpuContractIds.StreamRegisterFile) with
    { InferRamFromManagedArrays = true }).Diagnostics,
    HybridCpuDiagnosticCodes.ImplicitRam, "implicit byte array RAM");
mutation++;
MustContain(HybridCpuStateInventory.Evaluate(scheduler with { NominalOutputsOnly = true }).Diagnostics,
    HybridCpuDiagnosticCodes.NominalOnly, "fake scheduler-only outputs");
mutation++;
MustContain(HybridCpuStateInventory.Evaluate(
    scheduler with { ContractId = "hybridcpu.unknown.v1" }).Diagnostics,
    HybridCpuDiagnosticCodes.UnknownStateContract, "unknown state adapter");
mutation++;
Positive(HybridCpuStateInventory.Evaluate(scheduler with { ClockName = "wrong" }).Status ==
    HybridCpuStateAdmissionStatus.Refused, "unsupported clock is refused, not blocked as safe");

ExpectRefusal(() => new GlobalCycleCounterAdaptedComponent().Describe(null!),
    HybridCpuDiagnosticCodes.MissingTemporalFact);
ExpectRefusal(() => new MicroOpSchedulerAdaptedComponent().Describe(null!),
    HybridCpuDiagnosticCodes.MissingTemporalFact);
ExpectRefusal(() => new StreamRegisterFileAdaptedComponent().Describe(null!),
    HybridCpuDiagnosticCodes.MissingTemporalFact);
ExpectRefusal(() => new HybridCpuTop().Describe(null!),
    HybridCpuDiagnosticCodes.CpuTopBlocked);

var baseline = string.Join("\n", HybridCpuArchitecture.Validate(arch with { SmtContexts = 3 })
    .Concat(HybridCpuStateInventory.Evaluate(scheduler).Diagnostics)
    .Select(d => $"{d.Code}|{d.ContractId}|{d.Detail}"));
for (var i = 0; i < 128; i++)
{
    var replay = string.Join("\n", HybridCpuArchitecture.Validate(arch with { SmtContexts = 3 })
        .Concat(HybridCpuStateInventory.Evaluate(scheduler).Diagnostics)
        .Select(d => $"{d.Code}|{d.ContractId}|{d.Detail}"));
    Check(replay == baseline, "stable refusal diagnostic deterministic replay");
    replays++;
}

Console.WriteLine($"P12 contracts PASS; positive={positive}; negative={negative}; mutations={mutation}; deterministicReplays={replays}");
Console.WriteLine("CONTRACT-ONLY. BLOCKED state/CPU. NOT synthesis, CPU execution, or independent equivalence.");
