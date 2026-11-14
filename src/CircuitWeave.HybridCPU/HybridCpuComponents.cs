using CircuitWeave.Components;
using CircuitWeave.HWIR;

namespace CircuitWeave.HybridCPU;

/// <summary>Golden imports are not verified bindings; never vendor or modify the Golden ISE.</summary>
public sealed class ScalarAddWordImportedComponent : HwImportedComponent { }

/// <summary>Explicitly blocked counter: no independently attested cycle/reset/stall transition.</summary>
public sealed class GlobalCycleCounterAdaptedComponent : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        HybridCpuStateInventory.RefuseElaboration(HybridCpuContractIds.GlobalCycleCounter);
}

/// <summary>Explicitly blocked until packed nomination, clock/reset/stall and retire timing are proven.</summary>
public sealed class MicroOpSchedulerAdaptedComponent : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        HybridCpuStateInventory.RefuseElaboration(HybridCpuContractIds.Scheduler);
}

/// <summary>Explicitly blocked: CLR arrays are not a synthesized RAM with inferred port semantics.</summary>
public sealed class StreamRegisterFileAdaptedComponent : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        HybridCpuStateInventory.RefuseElaboration(HybridCpuContractIds.StreamRegisterFile);
}

public sealed class HybridCpuTop : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        throw new HybridCpuContractException(HybridCpuDiagnosticCodes.CpuTopBlocked,
            HybridCpuContractIds.CpuTop,
            "Only architectural contracts exist. CPU RTL requires independent sequential/retire evidence after INT-08/09/10/11.");
}

public static class HybridCpuGoldenIdentity
{
    public const string Repository = "https://github.com/yuriyyak23/HybridCPU-v2";
    public const string ReferenceCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    public const string ScalarAluType = "YAKSys_Hybrid_CPU.Core.ScalarAluOps";
    public const string AddWordMember = "AddWord";
    public const int VliwWidth = 8;
    public const int SmtWays = 4;
    public const int AluLanes = 4;
    public const int LsuLanes = 2;
    public const int SharedDmaMatrixTileLane = 6;
    public const int BranchSystemLane = 7;
}
