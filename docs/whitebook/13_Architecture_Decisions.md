# Architecture decision authority

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

ADRs are normative choice records: manifest-first, dual authoring modes, portable HWIR, CIRCT adapters, target IP providers, independent verification, .NET 11 host and frozen Golden ISA. A new material semantic shape requires new ADR and compatibility test.

## Non-negotiable invariants

Architecture changes cannot be smuggled in under optimization or package upgrades. Claims and verified evidence must remain separable.

## Initial work

ADR versions and review gate.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
