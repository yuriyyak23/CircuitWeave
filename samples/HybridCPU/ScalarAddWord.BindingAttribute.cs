// DESIGN SKETCH ONLY. This file deliberately does not reference Golden ISE assembly.
using CircuitWeave.Contracts;
using CircuitWeave.Components;

namespace CircuitWeave.Samples.HybridCPU;

[HwModule("scalar_addw")]
[HwCombinational]
[HwLatency(0)]
public sealed class ScalarAddWordBindingAdapter : HwImportedComponent
{
    // Exact Golden type + internal AddWord(uint64,uint64) identity is expressed
    // by samples/HybridCPU/bindings.v0.2.json and checked by future resolver.
}
