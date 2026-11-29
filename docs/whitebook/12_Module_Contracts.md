# Module contract schema

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Every module names ports and widths, direction, clock/reset, latency, initiation interval, faults, memory accesses, backpressure, source identity, target and verification requirements. CPU architectural tags identify contexts, lanes, instruction class and retire effects.

## Non-negotiable invariants

Port adapters must not alter behavior silently. A module is not automatically functionally equivalent because a clock or semantic ID matches. Multi-clock requires explicit CDC and proof.

## Initial work

Contract DTOs, deterministic canonicalization and negative tests.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
