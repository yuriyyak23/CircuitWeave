# Golden model has semantic authority

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Treat ISE functional reference and documented CPU contracts as authoritative, not source AST alone. Source ownership, loader/runtime legality, retire and OS publication boundaries remain distinct. One CPU context is not all 4-way SMT contexts.

## Non-negotiable invariants

ISA VLIW compiler scheduling/bundling/regalloc is not RTL scheduling. Code may be an emulation artifact rather than timing specification. Memory side-effects and lane6 HardPinned must be preserved.

## Initial work

Never modify upstream Golden ISE in this CircuitWeave repository.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
