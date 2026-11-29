# Capability-based fail-closed approach

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Profiles separate pure scalar functions, bounded loops, fixed-layout values, clocked state, memory protocols and external IP. Hardware authors can declare intent but only a validator establishes admissibility.

## Non-negotiable invariants

Generic BCL, heap, virtual dispatch, GC, EH, async, float and external impure calls remain unsupported by default. C# language version is not hardware language profile.

## Initial work

Stable refusal codes and capability coverage matrix.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
