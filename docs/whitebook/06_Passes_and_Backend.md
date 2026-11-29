# Lowering and CIRCT

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Passes consume validated HWIR. The intended CIRCT path lowers to textual MLIR (hw/comb/seq), then uses pinned tooling for SystemVerilog emission. Optional native adapters are experiments. The presence of scalar MLIR lowering is not a qualified production CIRCT execution path.

## Non-negotiable invariants

Backend cannot silently change precision, latency, faults, memory contract or clock; emit must retain provenance and explicit toolchain versions. An error or unsupported opcode is no accepted RTL.

## Current qualification boundary

At the review recorded in [status](../current/STATUS.md), production native `EmitAsync` is blocked (`HWC0709`) and experimental native adapters throw. The separate C# HLS candidate producer can produce a bounded candidate artifact; that does not change the production native CIRCT qualification state or establish equivalence.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
