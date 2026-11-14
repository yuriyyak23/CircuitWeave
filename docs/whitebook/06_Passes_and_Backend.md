# Lowering and CIRCT

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Passes consume validated HWIR. Initial stable backend is textual MLIR (hw/comb/seq) followed by pinned circt-opt and SystemVerilog emission. MlirNet or native C API adapters are optional experiments, not mandatory dependencies.

## Non-negotiable invariants

Backend cannot silently change precision, latency, faults, memory contract or clock; emit must retain provenance and explicit toolchain versions. An error or unsupported opcode is no accepted RTL.

## Initial work

CLI provider backend and SV syntactic/synthesis smoke.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
