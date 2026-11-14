using System.Collections.Immutable;
using CircuitWeave.HWIR;

namespace CircuitWeave.HybridCPU;

public enum HybridCpuStateKind
{
    GlobalCycleCounter,
    MicroOpScheduler,
    StreamRegisterFile
}

public enum HybridCpuTemporalFactKind
{
    ClockEdge,
    ResetPolarity,
    ResetKind,
    ResetPriority,
    StallTransition,
    CounterTransition,
    SmtArbitration,
    PackedNominationLayout,
    NominationHandshake,
    PortGeometry,
    ReadLatency,
    ReadDuringWrite,
    ReadWriteCollision,
    StorageGeometry,
    TrapReplay
}

/// <summary>A null qualified value is an explicitly unresolved temporal fact, not a default.</summary>
public sealed record HybridCpuTemporalFact(
    string Id, HybridCpuTemporalFactKind Kind, string? QualifiedValue);

public sealed record HybridCpuStateContract(
    string Id, HybridCpuStateKind Kind, string GoldenSourceSymbol,
    string NominalClockName, string NominalResetName,
    ImmutableArray<string> ManagedStorageTypes,
    ImmutableArray<HybridCpuTemporalFact> RequiredFacts);

public enum HybridCpuStateAdmissionStatus
{
    Blocked,
    Refused
}

/// <summary>Caller declarations are inputs to a refusal gate, never evidence of qualified timing.</summary>
public sealed record HybridCpuStateRequest(
    string ContractId, string ClockName, string ResetName,
    HybridCpuScheduleDomain ScheduleDomain,
    bool InferRamFromManagedArrays, bool NominalOutputsOnly);

public sealed record HybridCpuStateAdmissionResult(
    HybridCpuStateAdmissionStatus Status, ImmutableArray<HybridCpuDiagnostic> Diagnostics)
{
    public bool CanElaborateOrEmitRtl => false;
}

public static class HybridCpuStateInventory
{
    private static HybridCpuTemporalFact Fact(string owner, HybridCpuTemporalFactKind kind) =>
        new($"{owner}.required.{kind.ToString().ToLowerInvariant()}.v1", kind, null);

    private static ImmutableArray<HybridCpuTemporalFact> Facts(
        string id, params HybridCpuTemporalFactKind[] kinds) =>
        kinds.Select(kind => Fact(id, kind)).ToImmutableArray();

    /// <summary>Manifest core_clk/core_reset are nominal names only; edges and behavior remain unknown.</summary>
    public static ImmutableArray<HybridCpuStateContract> Contracts { get; } = ImmutableArray.Create(
        new HybridCpuStateContract(
            HybridCpuContractIds.GlobalCycleCounter,
            HybridCpuStateKind.GlobalCycleCounter,
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.GlobalCycleCounter",
            "core_clk", "core_reset",
            ImmutableArray<string>.Empty,
            Facts(HybridCpuContractIds.GlobalCycleCounter,
                HybridCpuTemporalFactKind.ClockEdge,
                HybridCpuTemporalFactKind.ResetPolarity,
                HybridCpuTemporalFactKind.ResetKind,
                HybridCpuTemporalFactKind.ResetPriority,
                HybridCpuTemporalFactKind.StallTransition,
                HybridCpuTemporalFactKind.CounterTransition)),
        new HybridCpuStateContract(
            HybridCpuContractIds.Scheduler,
            HybridCpuStateKind.MicroOpScheduler,
            "YAKSys_Hybrid_CPU.Core.MicroOpScheduler",
            "core_clk", "core_reset",
            ImmutableArray.Create("MicroOp?[]"),
            Facts(HybridCpuContractIds.Scheduler,
                HybridCpuTemporalFactKind.ClockEdge,
                HybridCpuTemporalFactKind.ResetPolarity,
                HybridCpuTemporalFactKind.ResetKind,
                HybridCpuTemporalFactKind.ResetPriority,
                HybridCpuTemporalFactKind.StallTransition,
                HybridCpuTemporalFactKind.SmtArbitration,
                HybridCpuTemporalFactKind.PackedNominationLayout,
                HybridCpuTemporalFactKind.NominationHandshake,
                HybridCpuTemporalFactKind.TrapReplay)),
        new HybridCpuStateContract(
            HybridCpuContractIds.StreamRegisterFile,
            HybridCpuStateKind.StreamRegisterFile,
            "YAKSys_Hybrid_CPU.Memory.StreamRegisterFile",
            "core_clk", "core_reset",
            ImmutableArray.Create("RegisterEntry[]", "byte[]"),
            Facts(HybridCpuContractIds.StreamRegisterFile,
                HybridCpuTemporalFactKind.ClockEdge,
                HybridCpuTemporalFactKind.ResetPolarity,
                HybridCpuTemporalFactKind.ResetKind,
                HybridCpuTemporalFactKind.ResetPriority,
                HybridCpuTemporalFactKind.StallTransition,
                HybridCpuTemporalFactKind.PortGeometry,
                HybridCpuTemporalFactKind.StorageGeometry,
                HybridCpuTemporalFactKind.ReadLatency,
                HybridCpuTemporalFactKind.ReadDuringWrite,
                HybridCpuTemporalFactKind.ReadWriteCollision)));

    public static HybridCpuStateContract? Find(string id) =>
        Contracts.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    public static HybridCpuStateRequest NominalRequest(string id) =>
        new(id, "core_clk", "core_reset", HybridCpuScheduleDomain.RtlCycleExecution, false, false);

    /// <summary>Always blocked on main: caller claims cannot manufacture missing Golden timing evidence.</summary>
    public static HybridCpuStateAdmissionResult Evaluate(HybridCpuStateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ImmutableArray<HybridCpuDiagnostic>.Builder errors = ImmutableArray.CreateBuilder<HybridCpuDiagnostic>();
        HybridCpuStateContract? contract = Find(request.ContractId);
        if (contract is null)
        {
            errors.Add(new(HybridCpuDiagnosticCodes.UnknownStateContract,
                request.ContractId ?? "(null)", "Unknown qualified state contract ID."));
            return new(HybridCpuStateAdmissionStatus.Refused, errors.ToImmutable());
        }

        bool invalid = false;
        void Reject(string code, string detail)
        {
            errors.Add(new(code, contract.Id, detail));
            invalid = true;
        }
        if (request.ClockName != contract.NominalClockName ||
            request.ResetName != contract.NominalResetName)
            Reject(HybridCpuDiagnosticCodes.WrongClockOrReset,
                "Only nominal core_clk/core_reset identities are inventoried; neither timing edge nor reset behavior is qualified.");
        if (request.ScheduleDomain != HybridCpuScheduleDomain.RtlCycleExecution)
            Reject(HybridCpuDiagnosticCodes.SchedulerDomain,
                "Software VLIW scheduling is not an RTL cycle schedule.");
        if (request.InferRamFromManagedArrays)
            Reject(HybridCpuDiagnosticCodes.ImplicitRam,
                "CLR MicroOp?[], RegisterEntry[] and byte[] cannot implicitly become RAM.");
        if (request.NominalOutputsOnly)
            Reject(HybridCpuDiagnosticCodes.NominalOnly,
                "Nominal scheduler outputs without state/retire/nomination semantics cannot qualify.");

        foreach (HybridCpuTemporalFact fact in contract.RequiredFacts)
        {
            if (fact.QualifiedValue is null)
                errors.Add(new(HybridCpuDiagnosticCodes.MissingTemporalFact, fact.Id,
                    $"Unqualified {fact.Kind}: explicit source-based temporal contract and independent cycle evidence required."));
        }
        errors.Add(new(HybridCpuDiagnosticCodes.NoStateImplementation, contract.Id,
            "Stateful RTL adapter intentionally absent; requires deferred integration gates INT-07/08/09."));
        return new(invalid ? HybridCpuStateAdmissionStatus.Refused : HybridCpuStateAdmissionStatus.Blocked,
            errors.ToImmutable());
    }

    /// <summary>Invoked from imported-component boundary: never returns a fabricated HWIR graph.</summary>
    public static HwModule RefuseElaboration(string contractId)
    {
        HybridCpuStateAdmissionResult assessment = Evaluate(NominalRequest(contractId));
        HybridCpuDiagnostic diagnostic = assessment.Diagnostics[0];
        throw new HybridCpuContractException(diagnostic.Code, diagnostic.ContractId, diagnostic.Detail);
    }
}
