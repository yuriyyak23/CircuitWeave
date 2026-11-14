// DESIGN SKETCH ONLY. Describe intentionally fail-closed until port wiring is proven.
using CircuitWeave.Components;
using CircuitWeave.HWIR;

namespace CircuitWeave.Samples.HybridCPU;

public sealed class HybridCpuTopSketch : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext context) =>
        throw new NotImplementedException("Four ALU-class lanes are not enough to qualify a CPU.");
}
