# Component and hardware primitives

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Define HwExpr<TBits>, HwPort<TBits>, HwReg<TBits>, HwMemory<TBits>, HwChannel<T>, HwClock/HwReset and module instances. Typed bit-vector widths and operation signedness are hardware contracts, not assumptions derived from CLR object layout.

## Non-negotiable invariants

No implicit width extensions, no combinational cycles, no dual drivers, no implicit latch, explicit CDC and read-during-write semantics. Component inheritance is authoring convenience, not silicon inheritance.

## Initial work

Pure builder, deterministic identity, contract-generated hardware graph.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
