# Migration from CloseToHSL

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Golden source stays read-only. ScalarAluOps.AddWord is a combinational candidate, MicroOpScheduler.GlobalCycleCounter is a state-mapping question, StreamRegisterFile contains CLR arrays requiring explicit memory layout/ports/timing. Typed-slot 8 lanes, 4 SMT contexts, lane6 DMA/MatrixTile HardPinned are preserved.

## Non-negotiable invariants

Never map MicroOp?[] to SRAM merely because it is an array. Strict owner approval for architecture-changing interpretation. Architectural retire/memory effects remain observable oracle boundary.

## Initial work

Scalar subset then clocked counter then scheduler/regfile and CPU scalar slice.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
