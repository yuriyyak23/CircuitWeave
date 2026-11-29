# Attributes express intention

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Attributes live in independent CircuitWeave.Contracts and optionally in external adapter assemblies. HwModule, HwCombinational, HwClocked, HwLatency, HwRegister, HwMemory, HwReset, HwUseIp, HwWidth and HwImportMethod annotate expected hardware interpretation.

## Non-negotiable invariants

Attributes do not grant trusted source-body ownership, no automatic permission to execute, no proof of synthesizability. Attribute/manifest contradictions refuse. Partial declarations only merge inside the same assembly.

## Initial work

An external adapter can reference internal Golden symbols through exact manifest selector rather than CLR access.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
