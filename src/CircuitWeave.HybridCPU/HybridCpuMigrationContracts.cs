using System.Collections.Immutable;

namespace CircuitWeave.HybridCPU;

/// <summary>Stable, source-inventory-only IDs. None is a verified hardware binding.</summary>
public static class HybridCpuContractIds
{
    public const string Architecture = "hybridcpu.arch.typed-lanes.v1";
    public const string SoftwareVliw = "hybridcpu.schedule.software-vliw.v1";
    public const string RtlCycle = "hybridcpu.schedule.rtl-cycle.v1";
    public const string GlobalCycleCounter = "hybridcpu.scheduler.global-cycle.v1";
    public const string Scheduler = "hybridcpu.scheduler.nomination.v1";
    public const string StreamRegisterFile = "hybridcpu.memory.srf.v1";
    public const string CpuTop = "hybridcpu.cpu-top.v1";
    public static string Lane(int index)
    {
        if (index < 0 || index >= HybridCpuGoldenIdentity.VliwWidth)
            throw new HybridCpuContractException(HybridCpuDiagnosticCodes.InvalidContractId,
                Architecture, $"Invalid typed lane index {index}; expected 0..{HybridCpuGoldenIdentity.VliwWidth - 1}.");
        return $"hybridcpu.lane.{index}.v1";
    }
    public static string Effect(HybridCpuEffectKind kind) => kind switch
    {
        HybridCpuEffectKind.ProgramCounter => "hybridcpu.effect.pc.v1",
        HybridCpuEffectKind.Retire => "hybridcpu.effect.retire.v1",
        HybridCpuEffectKind.Memory => "hybridcpu.effect.memory.v1",
        HybridCpuEffectKind.Trap => "hybridcpu.effect.trap.v1",
        _ => throw new HybridCpuContractException(HybridCpuDiagnosticCodes.InvalidContractId,
            Architecture, $"Unknown architectural effect kind: {(int)kind}.")
    };
}

public static class HybridCpuDiagnosticCodes
{
    public const string SmtCount = "CW-P12-ARCH-001";
    public const string LaneShape = "CW-P12-ARCH-002";
    public const string LaneIdentity = "CW-P12-ARCH-003";
    public const string HardPin = "CW-P12-ARCH-004";
    public const string MissingEffect = "CW-P12-ARCH-005";
    public const string SchedulingBoundary = "CW-P12-ARCH-006";
    public const string InvalidContractId = "CW-P12-ARCH-007";
    public const string RetireOrdering = "CW-P12-RETIRE-001";
    public const string InvalidRetireContext = "CW-P12-RETIRE-002";
    public const string RetireEffect = "CW-P12-RETIRE-003";
    public const string EmptyRetireTrace = "CW-P12-RETIRE-004";
    public const string RetireTraceLimit = "CW-P12-RETIRE-005";
    public const string UnknownStateContract = "CW-P12-STATE-001";
    public const string WrongClockOrReset = "CW-P12-CLOCK-001";
    public const string ImplicitRam = "CW-P12-MEM-001";
    public const string SchedulerDomain = "CW-P12-SCHED-001";
    public const string NominalOnly = "CW-P12-STATE-002";
    public const string MissingTemporalFact = "CW-P12-TIME-001";
    public const string NoStateImplementation = "CW-P12-STATE-003";
    public const string CpuTopBlocked = "CW-P12-CPU-001";
}

public sealed record HybridCpuDiagnostic(string Code, string ContractId, string Detail);

public sealed class HybridCpuContractException(string code, string contractId, string detail)
    : InvalidOperationException($"{code} [{contractId}]: {detail}")
{
    public string Code { get; } = code;
    public string ContractId { get; } = contractId;
}

public enum HybridCpuLaneRole
{
    ScalarAlu,
    LoadStore,
    SharedDmaMatrixTile,
    BranchSystem
}

public enum HybridCpuEffectKind
{
    ProgramCounter,
    Retire,
    Memory,
    Trap
}

public enum HybridCpuScheduleDomain
{
    SoftwareVliwNomination,
    RtlCycleExecution
}

/// <summary>Hardware inventory, not cycle behavior, implementation, or a Golden equivalence claim.</summary>
public sealed record HybridCpuLaneContract(
    string Id, int Index, HybridCpuLaneRole Role, bool HardPinned, string FunctionalScope);

public sealed record HybridCpuEffectContract(string Id, HybridCpuEffectKind Kind);

public sealed record HybridCpuScheduleContract(string Id, HybridCpuScheduleDomain Domain);

public sealed record HybridCpuArchitectureContract(
    string Id, int SmtContexts, int VliwWidth,
    ImmutableArray<HybridCpuLaneContract> Lanes,
    ImmutableArray<HybridCpuEffectContract> Effects,
    ImmutableArray<HybridCpuScheduleContract> SchedulingDomains);

/// <summary>Observation metadata for independent future oracles; does not synthesize or simulate a CPU.</summary>
public sealed record HybridCpuRetireObservation(
    ulong GlobalOrder, int ContextIndex, ulong ContextOrder, int LaneIndex,
    bool HasProgramCounterEffect, bool HasRetireEffect,
    bool IsMemoryOperation, bool HasMemoryEffect,
    bool IsTrap, bool HasTrapEffect);

public static class HybridCpuArchitecture
{
    /// <summary>Maximum observations inspected for metadata invariants per call, not a CPU trace qualification budget.</summary>
    public const int MaxRetireObservations = 8192;

    public static HybridCpuArchitectureContract Inventory { get; } = new(
        HybridCpuContractIds.Architecture,
        HybridCpuGoldenIdentity.SmtWays,
        HybridCpuGoldenIdentity.VliwWidth,
        ImmutableArray.Create(
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(0), 0, HybridCpuLaneRole.ScalarAlu, false, "scalar-alu"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(1), 1, HybridCpuLaneRole.ScalarAlu, false, "scalar-alu"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(2), 2, HybridCpuLaneRole.ScalarAlu, false, "scalar-alu"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(3), 3, HybridCpuLaneRole.ScalarAlu, false, "scalar-alu"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(4), 4, HybridCpuLaneRole.LoadStore, false, "load-store"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(5), 5, HybridCpuLaneRole.LoadStore, false, "load-store"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(6), 6, HybridCpuLaneRole.SharedDmaMatrixTile, true, "DMA/MatrixTile"),
            new HybridCpuLaneContract(HybridCpuContractIds.Lane(7), 7, HybridCpuLaneRole.BranchSystem, false, "branch/system")),
        ImmutableArray.Create(
            new HybridCpuEffectContract(HybridCpuContractIds.Effect(HybridCpuEffectKind.ProgramCounter), HybridCpuEffectKind.ProgramCounter),
            new HybridCpuEffectContract(HybridCpuContractIds.Effect(HybridCpuEffectKind.Retire), HybridCpuEffectKind.Retire),
            new HybridCpuEffectContract(HybridCpuContractIds.Effect(HybridCpuEffectKind.Memory), HybridCpuEffectKind.Memory),
            new HybridCpuEffectContract(HybridCpuContractIds.Effect(HybridCpuEffectKind.Trap), HybridCpuEffectKind.Trap)),
        ImmutableArray.Create(
            new HybridCpuScheduleContract(HybridCpuContractIds.SoftwareVliw, HybridCpuScheduleDomain.SoftwareVliwNomination),
            new HybridCpuScheduleContract(HybridCpuContractIds.RtlCycle, HybridCpuScheduleDomain.RtlCycleExecution)));

    /// <summary>Exact architectural invariants; validation is structural, never proof of implementation.</summary>
    public static ImmutableArray<HybridCpuDiagnostic> Validate(HybridCpuArchitectureContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ImmutableArray<HybridCpuDiagnostic>.Builder errors = ImmutableArray.CreateBuilder<HybridCpuDiagnostic>();
        void Fail(string code, string detail) => errors.Add(new(code, HybridCpuContractIds.Architecture, detail));

        if (contract.Id != HybridCpuContractIds.Architecture ||
            contract.SmtContexts != HybridCpuGoldenIdentity.SmtWays)
            Fail(HybridCpuDiagnosticCodes.SmtCount, "Expected stable architecture ID and exactly 4 SMT contexts.");
        if (contract.VliwWidth != HybridCpuGoldenIdentity.VliwWidth ||
            contract.Lanes.IsDefaultOrEmpty || contract.Lanes.Length != HybridCpuGoldenIdentity.VliwWidth)
            Fail(HybridCpuDiagnosticCodes.LaneShape, "Expected exactly 8 typed VLIW lanes.");

        for (int i = 0; i < HybridCpuGoldenIdentity.VliwWidth; i++)
        {
            if (contract.Lanes.IsDefaultOrEmpty || i >= contract.Lanes.Length) continue;
            HybridCpuLaneContract? lane = contract.Lanes[i];
            HybridCpuLaneRole expectedRole = i switch
            {
                < 4 => HybridCpuLaneRole.ScalarAlu,
                < 6 => HybridCpuLaneRole.LoadStore,
                6 => HybridCpuLaneRole.SharedDmaMatrixTile,
                _ => HybridCpuLaneRole.BranchSystem
            };
            string expectedScope = i switch
            {
                < 4 => "scalar-alu",
                < 6 => "load-store",
                6 => "DMA/MatrixTile",
                _ => "branch/system"
            };
            if (lane is null || lane.Id != HybridCpuContractIds.Lane(i) || lane.Index != i ||
                lane.Role != expectedRole || lane.FunctionalScope != expectedScope)
                Fail(HybridCpuDiagnosticCodes.LaneIdentity, $"Lane {i} has wrong index, role, ID or scope.");
            if (lane is null || lane.HardPinned != (i == HybridCpuGoldenIdentity.SharedDmaMatrixTileLane))
                Fail(HybridCpuDiagnosticCodes.HardPin, $"Lane {i} must preserve its explicit HardPinned setting.");
        }

        foreach (HybridCpuEffectKind kind in Enum.GetValues<HybridCpuEffectKind>())
        {
            int count = contract.Effects.IsDefaultOrEmpty ? 0 :
                contract.Effects.Count(e => e is not null && e.Kind == kind &&
                    e.Id == HybridCpuContractIds.Effect(kind));
            if (count != 1)
                Fail(HybridCpuDiagnosticCodes.MissingEffect, $"Effect {kind} requires exactly one stable descriptor.");
        }
        if (!contract.Effects.IsDefaultOrEmpty && contract.Effects.Length != 4)
            Fail(HybridCpuDiagnosticCodes.MissingEffect, "Unexpected or duplicate architectural effects.");

        ImmutableArray<HybridCpuScheduleContract> domains = contract.SchedulingDomains;
        if (domains.IsDefaultOrEmpty || domains.Length != 2 ||
            domains.Count(s => s is not null && s.Id == HybridCpuContractIds.SoftwareVliw &&
                s.Domain == HybridCpuScheduleDomain.SoftwareVliwNomination) != 1 ||
            domains.Count(s => s is not null && s.Id == HybridCpuContractIds.RtlCycle &&
                s.Domain == HybridCpuScheduleDomain.RtlCycleExecution) != 1)
            Fail(HybridCpuDiagnosticCodes.SchedulingBoundary,
                "Software VLIW nomination must be distinct from RTL cycle execution.");

        return errors.ToImmutable();
    }

    /// <summary>Checks ordering and required observable effects on supplied trace metadata only.</summary>
    public static ImmutableArray<HybridCpuDiagnostic> ValidateRetireTrace(
        HybridCpuArchitectureContract contract, IEnumerable<HybridCpuRetireObservation> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ImmutableArray<HybridCpuDiagnostic>.Builder errors = ImmutableArray.CreateBuilder<HybridCpuDiagnostic>();
        errors.AddRange(Validate(contract));
        if (errors.Count != 0) return errors.ToImmutable();

        ulong? lastGlobal = null;
        ulong?[] lastContext = new ulong?[contract.SmtContexts];
        int observed = 0;
        foreach (HybridCpuRetireObservation? entry in observations)
        {
            if (++observed > MaxRetireObservations)
            {
                errors.Add(new(HybridCpuDiagnosticCodes.RetireTraceLimit, contract.Id,
                    $"Retire metadata exceeded the {MaxRetireObservations} observation budget; inspect a bounded window."));
                break;
            }
            if (entry is null)
            {
                errors.Add(new(HybridCpuDiagnosticCodes.RetireEffect, contract.Id,
                    "Null retire observation is not allowed."));
                continue;
            }
            if (entry.ContextIndex < 0 || entry.ContextIndex >= contract.SmtContexts ||
                entry.LaneIndex < 0 || entry.LaneIndex >= contract.VliwWidth)
            {
                errors.Add(new(HybridCpuDiagnosticCodes.InvalidRetireContext, contract.Id,
                    "Out-of-range SMT context or typed lane."));
                continue;
            }
            if ((lastGlobal.HasValue && entry.GlobalOrder <= lastGlobal.Value) ||
                (lastContext[entry.ContextIndex].HasValue &&
                 entry.ContextOrder <= lastContext[entry.ContextIndex]!.Value))
                errors.Add(new(HybridCpuDiagnosticCodes.RetireOrdering, contract.Id,
                    "Global retire order and each context-local order must be strictly increasing."));
            lastGlobal = entry.GlobalOrder;
            lastContext[entry.ContextIndex] = entry.ContextOrder;
            // A retired LSU-lane operation cannot self-declare non-memory to evade
            // the memory-effect requirement. DMA/MatrixTile and system lanes are mixed.
            bool isLsuLane = contract.Lanes[entry.LaneIndex].Role == HybridCpuLaneRole.LoadStore;
            if (!entry.HasProgramCounterEffect || !entry.HasRetireEffect ||
                (isLsuLane && !entry.IsMemoryOperation) ||
                ((isLsuLane || entry.IsMemoryOperation) && !entry.HasMemoryEffect) ||
                (entry.IsTrap && !entry.HasTrapEffect))
                errors.Add(new(HybridCpuDiagnosticCodes.RetireEffect, contract.Id,
                    "PC/retire, LSU memory classification/effect, and conditional memory/trap effects must be observable."));
        }
        if (observed == 0)
            errors.Add(new(HybridCpuDiagnosticCodes.EmptyRetireTrace, contract.Id,
                "No retire observations supplied; an empty trace cannot qualify CPU behavior."));
        return errors.ToImmutable();
    }
}
