# Reactor-inspired declarative hardware authoring

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

The component model intends to describe a static hierarchical hardware graph; component construction is host-side elaboration, not execution on each CPU tick. This design does not assert that every proposed factory or imported Describe path is supported. The current static builder and Seal boundary are described in [status](../current/STATUS.md); imported Describe fails closed there. Components need not link Golden ISE.

## Non-negotiable invariants

Elaboration must be deterministic and finite; no hidden environment/filesystem/time/random effects. Seal, validate, normalize and freeze before backend. An instance is not a subroutine call; register updates require clock/edge/reset.

## Initial work

Sketch Counter, ALU cluster and CPU top components with all ports.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
