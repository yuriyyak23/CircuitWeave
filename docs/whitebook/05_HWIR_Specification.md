# Portable HWIR 0.1

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

HWIR is a versioned immutable module graph containing ports, typed bitvectors, combinational operations, registers and next-state, memories, channels, assertions, instances, contracts and origins. It remains independent of CIRCT version and FPGA/ASIC providers.

## Non-negotiable invariants

Operations have explicit wrap/trap/shift/compare rules. State S(t+1) changes at a specified edge; reset, priority and enable are required. No implicit FPGA RAM assumptions or semantic inference from CLR field types.

## Initial work

Canonical serializer + source/link/evidence hashes + validator.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
