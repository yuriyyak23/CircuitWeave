# Architecture decision authority

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

ADRs record decisions and their status; listing a proposal does not approve it. Relevant topics include binding provenance, authoring modes, portable HWIR, CIRCT adapters, target providers, independent verification, the .NET host and the Golden ISA boundary. A material semantic change requires an appropriately reviewed decision and compatibility tests.

## Non-negotiable invariants

Architecture changes cannot be smuggled in under optimization or package upgrades. Claims and verified evidence must remain separable.

## Initial work

ADR versions and review gate.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
